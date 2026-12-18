using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Xml;
using DemaConsulting.CanvasNet.Packaging;
using DemaConsulting.CanvasNet.Svg.Model;

namespace DemaConsulting.CanvasNet.Svg.Serialization;

/// <summary>One element or text node of the raw document arena.</summary>
/// <remarks>Links are indexes into the arena, <c>-1</c> for none; the arena stores nodes in document order.</remarks>
internal struct RawNode
{
    /// <summary>Gets or sets a value indicating whether this node is character data.</summary>
    public bool IsText;

    /// <summary>Gets or sets a value indicating whether the element is outside the SVG namespace.</summary>
    public bool Foreign;

    /// <summary>Gets or sets a value indicating whether the binder gave the element a node of the model.</summary>
    public bool Bound;

    /// <summary>The local name of an element.</summary>
    public string Name;

    /// <summary>The number of elements before this one in document order, as a count of every element of the document.</summary>
    public int Ordinal;

    /// <summary>The character data of a text node.</summary>
    public string? Text;

    /// <summary>The parent element, or <c>-1</c> for the root.</summary>
    public int Parent;

    /// <summary>The first child node, or <c>-1</c>.</summary>
    public int FirstChild;

    /// <summary>The last child node, or <c>-1</c>.</summary>
    public int LastChild;

    /// <summary>The next sibling node, or <c>-1</c>.</summary>
    public int NextSibling;

    /// <summary>The index of the element's first attribute in the attribute table.</summary>
    public int AttrStart;

    /// <summary>The number of attributes.</summary>
    public int AttrCount;

    /// <summary>The 1-based source line.</summary>
    public int Line;
}

/// <summary>One attribute of the raw arena.</summary>
/// <param name="Name">
///     The local name for a no-namespace attribute, otherwise <c>xlink:</c>, <c>xml:</c>, or <c>cn:</c> plus the
///     local name.
/// </param>
/// <param name="Value">The value.</param>
/// <param name="Prefix">The namespace prefix the attribute was written with, or <see langword="null"/>.</param>
internal readonly record struct RawAttribute(string Name, string Value, string? Prefix = null);

/// <summary>
///     The first phase of loading: a flat arena of the document's elements and text, built in one forward pass
///     of a hardened XML reader while the load budgets are charged.
/// </summary>
/// <remarks>
///     The arena exists because a <c>style</c> element may follow the content it styles and a stream cannot be
///     read twice, and because selector matching needs ancestor links. It holds no <c>XElement</c>. The reader is
///     <see cref="SafeXml.CreateReader(Stream, int)"/>: no DTD, no external resolution, a character cap. Not
///     thread-safe.
/// </remarks>
internal sealed class SvgRawDocument : ICssElementSource
{
    /// <summary>The SVG namespace.</summary>
    public const string SvgNamespace = "http://www.w3.org/2000/svg";

    /// <summary>The XLink namespace, for <c>xlink:href</c>.</summary>
    private const string XlinkNamespace = "http://www.w3.org/1999/xlink";

    /// <summary>The XML namespace, for <c>xml:space</c>.</summary>
    private const string XmlNamespace = "http://www.w3.org/XML/1998/namespace";

    /// <summary>The position-binding namespace, for <c>cn:*</c>.</summary>
    private const string CanvasNetNamespace = "https://demaconsulting.com/canvasnet";

    /// <summary>The namespace of the declarations <c>xmlns</c> and <c>xmlns:*</c>, which are never attributes of the model.</summary>
    private const string XmlnsNamespace = "http://www.w3.org/2000/xmlns/";

    /// <summary>The most groups of dropped attributes reported separately; the rest are counted together.</summary>
    private const int MaxDroppedGroups = 100;

    /// <summary>The most attribute names listed for one group of dropped attributes.</summary>
    private const int MaxListedNames = 5;

    /// <summary>The attributes of the document root that carry no drawing, so that dropping them is not a loss.</summary>
    private static readonly HashSet<string> QuietRootAttributes = new(StringComparer.Ordinal)
    {
        "version", "baseProfile", "contentScriptType", "contentStyleType", "zoomAndPan",
    };

    /// <summary>The nodes in document order.</summary>
    private readonly List<RawNode> _nodes = [];

    /// <summary>The attributes of all elements, each element's attributes contiguous.</summary>
    private readonly List<RawAttribute> _attributes = [];

    /// <summary>The size budgets of this read.</summary>
    private readonly SvgReadLimits _limits;

    /// <summary>The counter of the characters the reader consumed.</summary>
    private readonly BoundedReadStream _counter;

    /// <summary>The characters of embedded image data (the values of the data URI attributes) kept so far.</summary>
    private long _imageDataCharacters;

    /// <summary>The characters of attribute values and text kept so far that are not embedded image data: a lower bound of the characters of the document.</summary>
    private long _contentCharacters;

    /// <summary>Which attributes the binder read, parallel to <see cref="_attributes"/>; null until the first is read.</summary>
    private bool[]? _consumed;

    /// <summary>Initializes an empty arena.</summary>
    /// <param name="limits">The size budgets.</param>
    /// <param name="counter">The counter of the characters the reader consumes.</param>
    private SvgRawDocument(SvgReadLimits limits, BoundedReadStream counter)
    {
        _limits = limits;
        _counter = counter;
    }

    /// <summary>Gets the number of nodes, text included.</summary>
    public int Count => _nodes.Count;

    /// <summary>Gets the number of element nodes.</summary>
    public int ElementCount { get; private set; }

    /// <summary>Gets the node at <paramref name="index"/>.</summary>
    /// <param name="index">The arena index.</param>
    /// <returns>A copy of the node.</returns>
    public RawNode this[int index] => _nodes[index];

    /// <inheritdoc/>
    public string GetName(int element) => _nodes[element].Name;

    /// <inheritdoc/>
    public int GetParent(int element) => _nodes[element].Parent;

    /// <summary>Enumerates the text of every style sheet: each SVG <c>style</c> element whose type is CSS, with its line.</summary>
    /// <returns>The sheets in document order.</returns>
    public IEnumerable<(string Text, int Line)> GetStyleSheets()
    {
        for (var i = 0; i < _nodes.Count; i++)
        {
            var node = _nodes[i];
            if (!node.IsText && !node.Foreign && node.Name == "style" && SvgCssCascade.IsStyleSheetType(GetAttribute(i, "type")))
            {
                yield return (GetText(i), node.Line);
            }
        }
    }

    /// <summary>Gets an attribute value of an element.</summary>
    /// <param name="element">The element's arena index.</param>
    /// <param name="name">The attribute name as stored (see <see cref="RawAttribute"/>).</param>
    /// <returns>The value, or <see langword="null"/> when the element has no such attribute.</returns>
    public string? GetAttribute(int element, string name)
    {
        var node = _nodes[element];
        for (var i = 0; i < node.AttrCount; i++)
        {
            var attribute = _attributes[node.AttrStart + i];
            if (string.Equals(attribute.Name, name, StringComparison.Ordinal))
            {
                return attribute.Value;
            }
        }

        return null;
    }

    /// <summary>Enumerates the attributes of an element.</summary>
    /// <param name="index">The element's arena index.</param>
    /// <returns>The attributes in document order.</returns>
    public IEnumerable<RawAttribute> GetAttributes(int index)
    {
        var node = _nodes[index];
        for (var i = 0; i < node.AttrCount; i++)
        {
            yield return _attributes[node.AttrStart + i];
        }
    }

    /// <summary>Gets an attribute value for the model, remembering that the model uses the attribute.</summary>
    /// <param name="element">The element's arena index.</param>
    /// <param name="name">The attribute name as stored (see <see cref="RawAttribute"/>).</param>
    /// <returns>The value, or <see langword="null"/> when the element has no such attribute.</returns>
    public string? ReadAttribute(int element, string name)
    {
        var node = _nodes[element];
        for (var i = 0; i < node.AttrCount; i++)
        {
            var at = node.AttrStart + i;
            if (string.Equals(_attributes[at].Name, name, StringComparison.Ordinal))
            {
                Consume(at);
                return _attributes[at].Value;
            }
        }

        return null;
    }

    /// <summary>Takes the attributes of an element that the model uses, remembering that it does.</summary>
    /// <param name="index">The element's arena index.</param>
    /// <param name="used">Tells whether the model uses an attribute.</param>
    /// <returns>The used attributes in document order.</returns>
    public List<RawAttribute> TakeAttributes(int index, Func<RawAttribute, bool> used)
    {
        var node = _nodes[index];
        var taken = new List<RawAttribute>();
        for (var i = 0; i < node.AttrCount; i++)
        {
            var at = node.AttrStart + i;
            if (used(_attributes[at]))
            {
                Consume(at);
                taken.Add(_attributes[at]);
            }
        }

        return taken;
    }

    /// <summary>Records that the model represents an element, so that the attributes it did not use are a loss.</summary>
    /// <param name="index">The element's arena index.</param>
    public void MarkBound(int index) => CollectionsMarshal.AsSpan(_nodes)[index].Bound = true;

    /// <summary>Lists the attributes that the model did not use on the elements it represents, grouped.</summary>
    /// <remarks>
    ///     An attribute of another namespace is grouped by namespace (all elements together), any other by the local name of
    ///     its element. The declarations <c>xmlns</c> and <c>xmlns:*</c> and the version information of the root are not a loss.
    ///     At most 100 groups are listed on their own.
    /// </remarks>
    /// <returns>The groups in the order of their first attribute.</returns>
    public List<SvgDroppedAttributes> DroppedAttributes()
    {
        var order = new List<(string? Namespace, string? Element)>();
        var groups = new Dictionary<(string? Namespace, string? Element), (int Count, List<string> Names, bool More, int Line)>();
        for (var i = 0; i < _nodes.Count; i++)
        {
            var node = _nodes[i];
            if (node.IsText || !node.Bound)
            {
                continue;
            }

            for (var j = 0; j < node.AttrCount; j++)
            {
                var at = node.AttrStart + j;
                var attribute = _attributes[at];
                if ((_consumed is not null && at < _consumed.Length && _consumed[at]) || (node.Parent < 0 && QuietRootAttributes.Contains(attribute.Name)))
                {
                    continue;
                }

                var (ns, local) = SplitForeign(attribute.Name);
                var key = ns is null ? (default(string), node.Name) : (ns, default(string));
                if (!groups.ContainsKey(key) && groups.Count >= MaxDroppedGroups)
                {
                    key = (null, null);
                }

                if (!groups.TryGetValue(key, out var group))
                {
                    group = (0, [], false, node.Line);
                    order.Add(key);
                }

                var more = group.More;
                if (!group.Names.Contains(local, StringComparer.Ordinal))
                {
                    if (group.Names.Count < MaxListedNames)
                    {
                        group.Names.Add(local);
                    }
                    else
                    {
                        more = true;
                    }
                }

                groups[key] = (group.Count + 1, group.Names, more, group.Line);
            }
        }

        return [.. order.Select(key =>
        {
            var group = groups[key];
            return new SvgDroppedAttributes(key.Namespace, key.Element, group.Count, string.Join(", ", group.Names) + (group.More ? ", ..." : string.Empty), group.Line);
        })];
    }

    /// <summary>Splits the stored name of an attribute into its namespace and local name.</summary>
    /// <param name="name">The stored name.</param>
    /// <returns>The namespace, <see langword="null"/> unless the attribute is in a namespace the model does not use, and the local name.</returns>
    private static (string? Namespace, string Local) SplitForeign(string name)
    {
        if (name.Length > 0 && name[0] == '{')
        {
            var close = name.IndexOf('}', StringComparison.Ordinal);
            return (name[1..close], name[(close + 1)..]);
        }

        return (null, name);
    }

    /// <summary>Remembers that the model used an attribute.</summary>
    /// <param name="at">The index in the attribute table.</param>
    private void Consume(int at)
    {
        // The table of a document that is read in two steps (the start tag, then the body) grows with the attributes
        if (_consumed is null || _consumed.Length < _attributes.Count)
        {
            Array.Resize(ref _consumed, _attributes.Count);
        }

        _consumed[at] = true;
    }

    /// <summary>Concatenates the character data of every text node below an element.</summary>
    /// <param name="index">The element's arena index.</param>
    /// <returns>The text; empty when there is none.</returns>
    public string GetText(int index)
    {
        var builder = new StringBuilder();
        for (var child = _nodes[index].FirstChild; child >= 0; child = _nodes[child].NextSibling)
        {
            if (_nodes[child].IsText)
            {
                builder.Append(_nodes[child].Text);
            }
        }

        return builder.ToString();
    }

    /// <summary>Counts the characters of text in the whole subtree below an element.</summary>
    /// <param name="index">The element's arena index.</param>
    /// <returns>The number of characters.</returns>
    public int CountTextCharacters(int index)
    {
        var total = 0;
        var stack = new Stack<int>();
        stack.Push(index);
        while (stack.Count > 0)
        {
            var current = stack.Pop();
            for (var child = _nodes[current].FirstChild; child >= 0; child = _nodes[child].NextSibling)
            {
                if (_nodes[child].IsText)
                {
                    total += _nodes[child].Text!.Length;
                }
                else
                {
                    stack.Push(child);
                }
            }
        }

        return total;
    }

    /// <summary>
    ///     Reads the start of the text of an element and its descendants, in document order, as a report about the element
    ///     quotes it.
    /// </summary>
    /// <param name="index">The element.</param>
    /// <returns>
    ///     The text with each run of white space collapsed to one space and no leading white space, cut after
    ///     <see cref="MaxSampleCharacters"/> characters other than white space; empty when the element holds none.
    /// </returns>
    public string SampleText(int index)
    {
        var sample = new StringBuilder();
        var count = 0;
        var pendingSpace = false;
        var stack = new Stack<int>();
        PushChildren(index, stack);
        while (stack.Count > 0)
        {
            var current = stack.Pop();
            if (!_nodes[current].IsText)
            {
                PushChildren(current, stack);
                continue;
            }

            foreach (var c in _nodes[current].Text!)
            {
                if (char.IsWhiteSpace(c))
                {
                    pendingSpace = sample.Length > 0;
                    continue;
                }

                if (count >= MaxSampleCharacters)
                {
                    return sample.ToString();
                }

                if (pendingSpace)
                {
                    sample.Append(' ');
                    pendingSpace = false;
                }

                sample.Append(c);
                count++;
            }
        }

        if (count == 0)
        {
            return string.Empty;
        }

        // A trailing space still separates the sample from text that follows it in the report
        if (pendingSpace)
        {
            sample.Append(' ');
        }

        return sample.ToString();
    }

    /// <summary>The most characters other than white space <see cref="SampleText"/> reads.</summary>
    public const int MaxSampleCharacters = 25;

    /// <summary>Tells whether an element has a descendant element with a name.</summary>
    /// <param name="index">The element.</param>
    /// <param name="name">The local name.</param>
    /// <returns><see langword="true"/> when a descendant has the name.</returns>
    public bool HasDescendantNamed(int index, string name)
    {
        var stack = new Stack<int>();
        PushChildren(index, stack);
        while (stack.Count > 0)
        {
            var current = stack.Pop();
            if (_nodes[current].IsText)
            {
                continue;
            }

            if (_nodes[current].Name == name)
            {
                return true;
            }

            PushChildren(current, stack);
        }

        return false;
    }

    /// <summary>Pushes the children of a node so that the first child is popped first.</summary>
    /// <param name="index">The node.</param>
    /// <param name="stack">The stack.</param>
    private void PushChildren(int index, Stack<int> stack)
    {
        var start = stack.Count;
        for (var child = _nodes[index].FirstChild; child >= 0; child = _nodes[child].NextSibling)
        {
            stack.Push(child);
        }

        // The children were pushed first to last; reverse that run so the first child ends on top
        var pushed = stack.Count - start;
        if (pushed > 1)
        {
            var run = new int[pushed];
            for (var i = 0; i < pushed; i++)
            {
                run[i] = stack.Pop();
            }

            foreach (var item in run)
            {
                stack.Push(item);
            }
        }
    }
    /// <summary>Reads <paramref name="stream"/> into an arena, charging the load budgets.</summary>
    /// <param name="stream">The readable stream; it is left open.</param>
    /// <param name="limits">The size budgets, or <see langword="null"/> for <see cref="SvgReadLimits.Default"/>.</param>
    /// <returns>The arena; node 0 is the <c>svg</c> root.</returns>
    /// <exception cref="InvalidDataException">
    ///     Thrown when the stream is not well-formed XML (the message names the line and column), declares a DTD,
    ///     exceeds the document budget (<see cref="SvgLimits.MaxDocumentCharacters"/> characters, not counting embedded image data) or the image budget, has a root other than <c>svg</c>,
    ///     or breaks an element, depth, attribute, or text limit of <see cref="SvgLimits"/>.
    /// </exception>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="stream"/> is null.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="stream"/> is not readable.</exception>
    public static SvgRawDocument Read(Stream stream, SvgReadLimits? limits = null)
    {
        limits ??= SvgReadLimits.Default;
        var counter = stream as BoundedReadStream ?? new BoundedReadStream(stream, limits.InputBytes);
        var document = new SvgRawDocument(limits, counter);
        try
        {
            using var reader = SafeXml.CreateReader(counter, limits.HardCharacters);
            document.Fill(reader);
        }
        catch (XmlException ex)
        {
            throw MalformedXml(ex);
        }

        return document;
    }

    /// <summary>
    ///     Reads only the root start-tag of <paramref name="stream"/> into an arena, and the rest of the document only when
    ///     <paramref name="needsBody"/> says the root alone is not enough.
    /// </summary>
    /// <remarks>
    ///     This is the header read that sizes a document without paying for its body: the cost of a typical document is the
    ///     root start-tag alone, however large the body is. When the body is requested but cannot be read (it is malformed,
    ///     or it breaks a budget), the arena falls back to the root alone, so the size still comes from the start-tag.
    /// </remarks>
    /// <param name="stream">The readable stream; it is left open.</param>
    /// <param name="needsBody">Decides, from the arena holding only the root, whether the whole document is read.</param>
    /// <param name="limits">The size budgets, or <see langword="null"/> for <see cref="SvgReadLimits.Default"/>.</param>
    /// <returns>The arena; node 0 is the <c>svg</c> root, with its descendants only when they were read.</returns>
    /// <exception cref="InvalidDataException">
    ///     Thrown when the stream is not well-formed XML up to the root start-tag, the root is not <c>svg</c>, or the root
    ///     start-tag breaks the character or attribute limit.
    /// </exception>
    public static SvgRawDocument ReadHeader(Stream stream, Func<SvgRawDocument, bool> needsBody, SvgReadLimits? limits = null)
    {
        limits ??= SvgReadLimits.Default;
        var counter = stream as BoundedReadStream ?? new BoundedReadStream(stream, limits.InputBytes);
        var document = new SvgRawDocument(limits, counter);
        try
        {
            using var reader = SafeXml.CreateReader(counter, limits.HardCharacters);
            if (reader.MoveToContent() != XmlNodeType.Element)
            {
                throw new InvalidDataException("The document's root element is not an <svg> element.");
            }

            document.AddElement(reader, ((IXmlLineInfo)reader).LineNumber, -1);
            if (!reader.IsEmptyElement && needsBody(document))
            {
                document.FillBody(reader);
            }
        }
        catch (XmlException ex)
        {
            throw MalformedXml(ex);
        }

        return document;
    }

    /// <summary>
    ///     Reads the rest of a document after its root start-tag, keeping the root alone when the rest cannot be read.
    /// </summary>
    /// <param name="reader">The reader positioned on the root start-tag.</param>
    private void FillBody(XmlReader reader)
    {
        var rootAttributes = _nodes[0].AttrCount;
        try
        {
            Fill(reader, 0);
        }
        catch (Exception ex) when (ex is XmlException or InvalidDataException)
        {
            // A malformed or over-budget body is the load's concern: the header still sizes the root from its start-tag
            var root = _nodes[0];
            root.FirstChild = -1;
            root.LastChild = -1;
            _nodes[0] = root;
            _nodes.RemoveRange(1, _nodes.Count - 1);
            _attributes.RemoveRange(root.AttrStart + rootAttributes, _attributes.Count - root.AttrStart - rootAttributes);
            ElementCount = 1;
        }
    }

    /// <summary>Drives <paramref name="reader"/> to the end of the document.</summary>
    /// <param name="reader">The hardened reader.</param>
    /// <param name="current">The element the reader is inside: <c>-1</c> before the root, <c>0</c> after the root start-tag.</param>
    private void Fill(XmlReader reader, int current = -1)
    {
        var lineInfo = (IXmlLineInfo)reader;
        while (reader.Read())
        {
            switch (reader.NodeType)
            {
                case XmlNodeType.Element:
                    current = AddElement(reader, lineInfo.LineNumber, current);
                    if (reader.IsEmptyElement)
                    {
                        current = _nodes[current].Parent;
                    }

                    break;

                case XmlNodeType.EndElement:
                    current = _nodes[current].Parent;
                    break;

                case XmlNodeType.Text:
                case XmlNodeType.CDATA:
                case XmlNodeType.Whitespace:
                case XmlNodeType.SignificantWhitespace:
                    if (current >= 0)
                    {
                        AddText(current, reader.Value, lineInfo.LineNumber);
                    }

                    break;

                default:
                    break;
            }
        }

        // The whole document was read: its characters that are not embedded image data are within the document budget
        CheckDocumentSize();
    }

    /// <summary>
    ///     Fails the load when the characters of the document read so far, less the embedded image data, are over the document
    ///     budget. Exact once the document is read to its end.
    /// </summary>
    /// <exception cref="InvalidDataException">Thrown when the document is over the budget.</exception>
    private void CheckDocumentSize()
    {
        if (_counter.Characters - _imageDataCharacters > _limits.DocumentCharacters)
        {
            throw DocumentTooLong();
        }
    }

    /// <summary>Makes the error of a document over the document budget.</summary>
    /// <returns>The exception.</returns>
    private InvalidDataException DocumentTooLong() =>
        new(string.Create(CultureInfo.InvariantCulture, $"The document is longer than {_limits.DocumentCharacters} characters, not counting embedded image data."));

    /// <summary>Adds an element node and its attributes, charging the element and depth budgets.</summary>
    /// <param name="reader">The reader positioned on the element.</param>
    /// <param name="line">The source line.</param>
    /// <param name="parent">The parent element, or <c>-1</c> for the root.</param>
    /// <returns>The new node's index.</returns>
    private int AddElement(XmlReader reader, int line, int parent)
    {
        // The root must be an svg element, checked before any budget so the error is the most useful one
        var foreign = reader.NamespaceURI.Length > 0 && reader.NamespaceURI != SvgNamespace;
        if (parent < 0 && (foreign || reader.LocalName != "svg"))
        {
            throw new InvalidDataException("The document's root element is not an <svg> element.");
        }

        // Charge the budgets: nesting depth (root is 1) and the total element count
        if (reader.Depth + 1 > SvgLimits.MaxDepth)
        {
            throw new InvalidDataException(
                string.Create(CultureInfo.InvariantCulture, $"The document's elements are nested deeper than {SvgLimits.MaxDepth} levels."));
        }

        if (++ElementCount > SvgLimits.MaxElements)
        {
            throw new InvalidDataException(
                string.Create(CultureInfo.InvariantCulture, $"The document contains more than {SvgLimits.MaxElements} elements."));
        }

        // Copy the attributes: the ones the model understands (no-namespace, xlink, xml, and the position bindings) and, under a name
        // that no lookup matches, those of other namespaces, so that what the model does not use can be reported
        var attrStart = _attributes.Count;
        if (reader.HasAttributes)
        {
            while (reader.MoveToNextAttribute())
            {
                var name = MapAttributeName(reader);

                // The size limit applies to every attribute, whichever namespace it is in; the value of a data URI is embedded
                // image data and is charged to the image budget instead, before it is kept
                var value = reader.Value;
                if (SvgLimits.IsDataUri(value))
                {
                    _imageDataCharacters += value.Length;
                    if (_imageDataCharacters > _limits.ImageDataCharacters)
                    {
                        throw new InvalidDataException(
                            string.Create(CultureInfo.InvariantCulture, $"The document embeds more than {_limits.ImageDataCharacters} characters of image data."));
                    }
                }
                else
                {
                    if (value.Length > SvgLimits.MaxAttributeLength)
                    {
                        throw new InvalidDataException(
                            string.Create(CultureInfo.InvariantCulture, $"The attribute '{(name is { Length: > 0 } && name[0] != '{' ? name : reader.LocalName)}' is longer than {SvgLimits.MaxAttributeLength} characters."));
                    }

                    ChargeContent(value.Length);
                }

                if (name is null)
                {
                    continue;
                }

                _attributes.Add(new RawAttribute(name, value, reader.Prefix));
            }

            reader.MoveToElement();
        }

        // Append the node to its parent's child list
        var index = _nodes.Count;
        _nodes.Add(new RawNode
        {
            Name = reader.LocalName,
            Ordinal = ElementCount - 1,
            Foreign = foreign,
            Parent = parent,
            FirstChild = -1,
            LastChild = -1,
            NextSibling = -1,
            AttrStart = attrStart,
            AttrCount = _attributes.Count - attrStart,
            Line = line,
        });
        Link(parent, index);
        return index;
    }

    /// <summary>Adds character data to an element, merging it into a directly preceding text node.</summary>
    /// <param name="parent">The element receiving the text.</param>
    /// <param name="value">The characters.</param>
    /// <param name="line">The source line.</param>
    private void AddText(int parent, string value, int line)
    {
        ChargeContent(value.Length);

        // Merge with the previous sibling when that is text too (a text node followed by CDATA)
        var last = _nodes[parent].LastChild;
        if (last >= 0 && _nodes[last].IsText)
        {
            var merged = _nodes[last].Text + value;
            CheckText(merged);
            CollectionsMarshal.AsSpan(_nodes)[last].Text = merged;
            return;
        }

        CheckText(value);
        var index = _nodes.Count;
        _nodes.Add(new RawNode
        {
            IsText = true,
            Name = string.Empty,
            Text = value,
            Parent = parent,
            FirstChild = -1,
            LastChild = -1,
            NextSibling = -1,
            Line = line,
        });
        Link(parent, index);
    }

    /// <summary>
    ///     Charges the characters of an attribute value or a text run that is not embedded image data to the document budget, as
    ///     soon as they are kept, so that a document far over it is refused before its content fills the arena (the exact check,
    ///     which counts the markup too, follows when the document is read).
    /// </summary>
    /// <param name="characters">The characters.</param>
    /// <exception cref="InvalidDataException">Thrown when the content alone is over the document budget.</exception>
    private void ChargeContent(int characters)
    {
        _contentCharacters += characters;
        if (_contentCharacters > _limits.DocumentCharacters)
        {
            throw DocumentTooLong();
        }
    }

    /// <summary>Fails the load when a text run is longer than the limit.</summary>
    /// <param name="text">The run.</param>
    /// <exception cref="InvalidDataException">Thrown when the run exceeds <see cref="SvgLimits.MaxTextLength"/>.</exception>
    private static void CheckText(string text)
    {
        if (text.Length > SvgLimits.MaxTextLength)
        {
            throw new InvalidDataException(
                string.Create(CultureInfo.InvariantCulture, $"The document contains a text run longer than {SvgLimits.MaxTextLength} characters."));
        }
    }

    /// <summary>Appends <paramref name="child"/> to <paramref name="parent"/>'s child list.</summary>
    /// <param name="parent">The parent element, or <c>-1</c> when the child is the root.</param>
    /// <param name="child">The child index.</param>
    private void Link(int parent, int child)
    {
        if (parent < 0)
        {
            return;
        }

        var nodes = CollectionsMarshal.AsSpan(_nodes);
        var last = nodes[parent].LastChild;
        if (last < 0)
        {
            nodes[parent].FirstChild = child;
        }
        else
        {
            nodes[last].NextSibling = child;
        }

        nodes[parent].LastChild = child;
    }

    /// <summary>Maps the reader's current attribute to the arena's attribute name.</summary>
    /// <param name="reader">The reader positioned on an attribute.</param>
    /// <returns>The stored name (<c>{namespace}local</c> for a namespace the model does not use), or <see langword="null"/> for a namespace declaration.</returns>
    private static string? MapAttributeName(XmlReader reader) =>
        reader.NamespaceURI switch
        {
            "" => reader.LocalName,
            XlinkNamespace => "xlink:" + reader.LocalName,
            XmlNamespace => "xml:" + reader.LocalName,
            CanvasNetNamespace => "cn:" + reader.LocalName,
            XmlnsNamespace => null,
            _ => "{" + reader.NamespaceURI + "}" + reader.LocalName,
        };

    /// <summary>Builds the load error for a malformed document.</summary>
    /// <param name="ex">The reader's exception.</param>
    /// <returns>
    ///     An exception whose message is <c>The stream does not contain well-formed XML</c>, then the line and
    ///     column when the reader knows them, ending with a period; the reader's exception is kept as inner.
    /// </returns>
    private static InvalidDataException MalformedXml(XmlException ex)
    {
        var message = "The stream does not contain well-formed XML";
        if (ex.LineNumber > 0)
        {
            message += string.Create(CultureInfo.InvariantCulture, $" (line {ex.LineNumber}, column {ex.LinePosition})");
        }

        // Explain the double hyphen in a comment, which the reader's message only quotes; the hint is found in the
        // reader's English message, so on a runtime with localized messages only the location is added
        if (ex.Message.Contains("'--'", StringComparison.Ordinal))
        {
            message += ": '--' is not allowed inside an XML comment";
        }

        return new InvalidDataException(message + ".", ex);
    }
}
