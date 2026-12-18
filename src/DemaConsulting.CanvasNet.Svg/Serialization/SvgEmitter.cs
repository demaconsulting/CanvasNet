using System.Xml;
using DemaConsulting.CanvasNet.Svg.Model;

namespace DemaConsulting.CanvasNet.Svg.Serialization;

/// <summary>
///     The single-use worker behind <see cref="SvgWriter"/>: walks a model and emits it through an
///     <see cref="XmlWriter"/>. This file holds the structure, shapes, text, images, and resources; the style
///     attributes and the filter primitives are in the sibling partial files.
/// </summary>
/// <remarks>Not thread-safe; one instance writes one document.</remarks>
internal sealed partial class SvgEmitter
{
    /// <summary>The SVG namespace.</summary>
    private const string SvgNamespace = "http://www.w3.org/2000/svg";

    /// <summary>The XLink namespace.</summary>
    private const string XlinkNamespace = "http://www.w3.org/1999/xlink";

    /// <summary>The position-binding namespace.</summary>
    private const string CanvasNetNamespace = "https://demaconsulting.com/canvasnet";

    /// <summary>The writer receiving the markup.</summary>
    private readonly XmlWriter _xml;

    /// <summary>The writer options.</summary>
    private readonly SvgWriterOptions _options;

    /// <summary>The current element nesting depth, for indentation.</summary>
    private int _depth;

    /// <summary>The number of enclosing text elements; white space is content inside them.</summary>
    private int _textDepth;

    /// <summary>Initializes an emitter.</summary>
    /// <param name="xml">The writer to emit to.</param>
    /// <param name="options">The options.</param>
    public SvgEmitter(XmlWriter xml, SvgWriterOptions options)
    {
        _xml = xml;
        _options = options;
    }

    /// <summary>Writes a whole document.</summary>
    /// <param name="root">The root element.</param>
    public void WriteDocument(SvgRoot root)
    {
        _xml.WriteStartDocument();
        _xml.WriteStartElement("svg", SvgNamespace);
        _depth = 1;
        if (_options.XlinkHref)
        {
            _xml.WriteAttributeString("xmlns", "xlink", null, XlinkNamespace);
        }

        // Declare the binding namespace once on the root rather than on every bound element
        if (HasBinding(root))
        {
            _xml.WriteAttributeString("xmlns", "cn", null, CanvasNetNamespace);
        }

        Head(root);
        Length("width", root.Width);
        Length("height", root.Height);
        ViewBox(root.ViewBox);
        Attribute("preserveAspectRatio", root.AspectRatioSpecified || root.AspectRatio != SvgAspectRatio.Default ? SvgValueFormatter.AspectRatio(root.AspectRatio) : null);
        Tail(root);
        EndContainer(root, root.Children);
        _xml.WriteEndDocument();
        _xml.Flush();
    }

    /// <summary>Tells whether any node of a subtree carries position bindings.</summary>
    /// <param name="node">The subtree root.</param>
    /// <returns><see langword="true"/> when a binding exists below or at <paramref name="node"/>.</returns>
    private static bool HasBinding(SvgNode node) =>
        node.Extras?.Binding is not null || node.GetChildren().Any(HasBinding);

    /// <summary>Writes one node and its subtree.</summary>
    /// <param name="node">The node.</param>
    private void WriteNode(SvgNode node)
    {
        switch (node)
        {
            case SvgGroup g:
                Container("g", g);
                break;
            case SvgAnchor a:
                Container("a", a);
                break;
            case SvgSwitch s:
                Container("switch", s);
                break;
            case SvgDefs d:
                Container("defs", d);
                break;
            case SvgSymbol sym:
                Container("symbol", sym, () =>
                {
                    ViewBox(sym.ViewBox);
                    AspectRatio(sym.AspectRatio, SvgAspectRatio.Default);
                    Length("x", sym.X);
                    Length("y", sym.Y);
                    Length("width", sym.Width);
                    Length("height", sym.Height);
                });
                break;
            case SvgNestedSvg n:
                Container("svg", n, () =>
                {
                    LengthUnlessDefault("x", n.X);
                    LengthUnlessDefault("y", n.Y);
                    Length("width", n.Width);
                    Length("height", n.Height);
                    ViewBox(n.ViewBox);
                    AspectRatio(n.AspectRatio, SvgAspectRatio.Default);
                });
                break;
            case SvgClipPath c:
                Container("clipPath", c, () => Keyword("clipPathUnits", c.Units, SvgKeywords.Units));
                break;
            case SvgMask m:
                Container("mask", m, () =>
                {
                    Keyword("maskUnits", m.Units, SvgKeywords.Units);
                    Keyword("maskContentUnits", m.ContentUnits, SvgKeywords.Units);
                    Length("x", m.X);
                    Length("y", m.Y);
                    Length("width", m.Width);
                    Length("height", m.Height);
                });
                break;
            case SvgMarker marker:
                WriteMarker(marker);
                break;
            case SvgUse use:
                Leaf("use", use, () =>
                {
                    Href(use.Href is { } r ? "#" + r.Id : null);
                    LengthUnlessDefault("x", use.X);
                    LengthUnlessDefault("y", use.Y);
                    Length("width", use.Width);
                    Length("height", use.Height);
                });
                break;
            case SvgImage image:
                Leaf("image", image, () =>
                {
                    Href(image.Href?.Source);
                    LengthUnlessDefault("x", image.X);
                    LengthUnlessDefault("y", image.Y);
                    Length("width", image.Width);
                    Length("height", image.Height);
                    Attribute("preserveAspectRatio", ImageAspectRatio(image));
                });
                break;
            case SvgRect rect:
                Leaf("rect", rect, () =>
                {
                    LengthUnlessDefault("x", rect.X);
                    LengthUnlessDefault("y", rect.Y);
                    LengthUnlessDefault("width", rect.Width);
                    LengthUnlessDefault("height", rect.Height);
                    Length("rx", rect.Rx);
                    Length("ry", rect.Ry);
                });
                break;
            case SvgCircle circle:
                Leaf("circle", circle, () =>
                {
                    LengthUnlessDefault("cx", circle.Cx);
                    LengthUnlessDefault("cy", circle.Cy);
                    LengthUnlessDefault("r", circle.R);
                });
                break;
            case SvgEllipse ellipse:
                Leaf("ellipse", ellipse, () =>
                {
                    LengthUnlessDefault("cx", ellipse.Cx);
                    LengthUnlessDefault("cy", ellipse.Cy);
                    Length("rx", ellipse.Rx);
                    Length("ry", ellipse.Ry);
                });
                break;
            case SvgLine line:
                Leaf("line", line, () =>
                {
                    LengthUnlessDefault("x1", line.X1);
                    LengthUnlessDefault("y1", line.Y1);
                    LengthUnlessDefault("x2", line.X2);
                    LengthUnlessDefault("y2", line.Y2);
                });
                break;
            case SvgPolyline polyline:
                Leaf("polyline", polyline, () => Attribute("points", SvgValueFormatter.Points(polyline.Points)));
                break;
            case SvgPolygon polygon:
                Leaf("polygon", polygon, () => Attribute("points", SvgValueFormatter.Points(polygon.Points)));
                break;
            case SvgPath path:
                Leaf("path", path, () =>
                {
                    var data = SvgValueFormatter.PathData(path.D.Path);
                    Attribute("d", data.Length == 0 ? null : data);
                });
                break;
            case SvgText text:
                WriteText("text", text, text.Position, text.Content, null);
                break;
            case SvgTspan tspan:
                WriteText(tspan.Anchor ? "a" : "tspan", tspan, tspan.Position, tspan.Content, null);
                break;
            case SvgTextPath textPath:
                WriteText("textPath", textPath, textPath.Position, textPath.Content, () =>
                {
                    Href(textPath.Href is { } h ? "#" + h.Id : null);
                    Length("startOffset", textPath.StartOffset);
                });
                break;
            case SvgTextRun run:
                if (run.Raw.Length > 0)
                {
                    _xml.WriteString(run.Raw);
                }

                break;
            case SvgLinearGradient linear:
                WriteGradient("linearGradient", linear, () =>
                {
                    Length("x1", linear.X1);
                    Length("y1", linear.Y1);
                    Length("x2", linear.X2);
                    Length("y2", linear.Y2);
                });
                break;
            case SvgRadialGradient radial:
                WriteGradient("radialGradient", radial, () =>
                {
                    Length("cx", radial.Cx);
                    Length("cy", radial.Cy);
                    Length("r", radial.R);
                    Length("fx", radial.Fx);
                    Length("fy", radial.Fy);
                    Length("fr", radial.Fr);
                });
                break;
            case SvgStop stop:
                Leaf("stop", stop, () => Attribute("offset", SvgValueFormatter.Number(stop.Offset)));
                break;
            case SvgPattern pattern:
                WritePattern(pattern);
                break;
            case SvgFilter filter:
                WriteFilter(filter);
                break;
            case SvgFilterPrimitive primitive:
                WritePrimitive(primitive);
                break;
            default:
                // Opaque tombstones carry no content to write
                break;
        }
    }

    /// <summary>Formats the <c>preserveAspectRatio</c> of an <c>image</c>, with its <c>defer</c> keyword.</summary>
    /// <param name="image">The image.</param>
    /// <returns>The value, or <see langword="null"/> when it is the default without <c>defer</c>.</returns>
    private static string? ImageAspectRatio(SvgImage image)
    {
        var text = image.AspectRatio == SvgAspectRatio.Default && !image.DeferAspect ? null : SvgValueFormatter.AspectRatio(image.AspectRatio);
        return image.DeferAspect ? "defer " + text : text;
    }

    /// <summary>Writes a container element with its children.</summary>
    /// <param name="name">The element name.</param>
    /// <param name="element">The container.</param>
    /// <param name="attributes">Writes the element-specific attributes, or <see langword="null"/>.</param>
    private void Container(string name, SvgContainer element, Action? attributes = null)
    {
        Start(name);
        Head(element);
        attributes?.Invoke();
        Tail(element);
        EndContainer(element, element.Children);
    }

    /// <summary>Writes the title, description, and children of an element whose start tag is open, then ends it.</summary>
    /// <param name="element">The element.</param>
    /// <param name="children">The children to write.</param>
    private void EndContainer(SvgElement element, EquatableArray<SvgNode> children)
    {
        var hasContent = TitleAndDescription(element);
        foreach (var child in children)
        {
            WriteNode(child);
            hasContent = true;
        }

        End(hasContent);
    }

    /// <summary>Writes an element that has attributes and at most a title and description.</summary>
    /// <param name="name">The element name.</param>
    /// <param name="element">The element.</param>
    /// <param name="attributes">Writes the element-specific attributes.</param>
    private void Leaf(string name, SvgElement element, Action attributes)
    {
        Start(name);
        Head(element);
        attributes();
        Tail(element);
        End(TitleAndDescription(element));
    }

    /// <summary>Writes a <c>marker</c>.</summary>
    /// <param name="marker">The marker.</param>
    private void WriteMarker(SvgMarker marker) =>
        Container("marker", marker, () =>
        {
            LengthUnlessDefault("refX", marker.RefX);
            LengthUnlessDefault("refY", marker.RefY);
            Length("markerWidth", marker.MarkerWidth);
            Length("markerHeight", marker.MarkerHeight);
            Keyword("markerUnits", marker.MarkerUnits, SvgKeywords.MarkerUnits);
            Attribute("orient", marker.Orient is { } orient ? SvgValueFormatter.Orient(orient) : null);
            ViewBox(marker.ViewBox);
            Attribute("preserveAspectRatio", marker.AspectRatio is { } ratio ? SvgValueFormatter.AspectRatio(ratio) : null);
        });

    /// <summary>Writes a <c>text</c>, <c>tspan</c>, or <c>textPath</c>.</summary>
    /// <param name="name">The element name.</param>
    /// <param name="element">The element.</param>
    /// <param name="position">The position lists.</param>
    /// <param name="content">The content.</param>
    /// <param name="extra">Writes element-specific attributes, or <see langword="null"/>.</param>
    private void WriteText(string name, SvgElement element, SvgTextPosition position, EquatableArray<SvgNode> content, Action? extra)
    {
        Start(name);
        Head(element);
        extra?.Invoke();
        Attribute("x", position.X.IsEmpty ? null : SvgValueFormatter.Lengths(position.X));
        Attribute("y", position.Y.IsEmpty ? null : SvgValueFormatter.Lengths(position.Y));
        Attribute("dx", position.Dx.IsEmpty ? null : SvgValueFormatter.Lengths(position.Dx));
        Attribute("dy", position.Dy.IsEmpty ? null : SvgValueFormatter.Lengths(position.Dy));
        Attribute("rotate", position.Rotate.IsEmpty ? null : SvgValueFormatter.Numbers(position.Rotate));
        Length("textLength", position.TextLength);
        Tail(element);

        // White space inside text is content, so nothing is indented below it
        _textDepth++;
        var hasContent = TitleAndDescription(element);
        foreach (var child in content)
        {
            WriteNode(child);
            hasContent = true;
        }

        // End the element while still inside text so the end tag is not indented, then leave text
        End(hasContent);
        _textDepth--;
    }

    /// <summary>Writes a gradient and its stops.</summary>
    /// <param name="name">The element name.</param>
    /// <param name="gradient">The gradient.</param>
    /// <param name="specific">Writes the linear or radial attributes.</param>
    private void WriteGradient(string name, SvgGradient gradient, Action specific)
    {
        Start(name);
        Head(gradient);
        specific();
        Keyword("gradientUnits", gradient.Units, SvgKeywords.Units);
        Attribute("gradientTransform", gradient.GradientTransform is { } t ? SvgValueFormatter.Transform(t) : null);
        Keyword("spreadMethod", gradient.Spread, SvgKeywords.Spread);
        Href(gradient.Template is { } template ? "#" + template.Id : null, always: true);
        Tail(gradient);
        var hasContent = TitleAndDescription(gradient);
        foreach (var stop in gradient.Stops)
        {
            WriteNode(stop);
            hasContent = true;
        }

        End(hasContent);
    }

    /// <summary>Writes a <c>pattern</c>.</summary>
    /// <param name="pattern">The pattern.</param>
    private void WritePattern(SvgPattern pattern)
    {
        Start("pattern");
        Head(pattern);
        Length("x", pattern.X);
        Length("y", pattern.Y);
        Length("width", pattern.Width);
        Length("height", pattern.Height);
        Keyword("patternUnits", pattern.Units, SvgKeywords.Units);
        Keyword("patternContentUnits", pattern.ContentUnits, SvgKeywords.Units);
        Attribute("patternTransform", pattern.PatternTransform is { } t ? SvgValueFormatter.Transform(t) : null);
        ViewBox(pattern.ViewBox);
        Attribute("preserveAspectRatio", pattern.AspectRatio is { } ratio ? SvgValueFormatter.AspectRatio(ratio) : null);
        Href(pattern.Template is { } template ? "#" + template.Id : null, always: true);
        Tail(pattern);
        EndContainer(pattern, pattern.Children);
    }

    /// <summary>Starts an element, indenting when requested.</summary>
    /// <param name="name">The element name.</param>
    private void Start(string name)
    {
        Indent();
        _xml.WriteStartElement(name);
        _depth++;
    }

    /// <summary>Ends the current element.</summary>
    /// <param name="hadContent"><see langword="true"/> when the element has child nodes, so the end tag is indented.</param>
    private void End(bool hadContent)
    {
        _depth--;
        if (hadContent)
        {
            Indent();
        }

        _xml.WriteEndElement();
    }

    /// <summary>Writes a line break and the indentation of the current depth, outside text.</summary>
    private void Indent()
    {
        if (_options.Indent && _textDepth == 0)
        {
            _xml.WriteWhitespace("\n" + new string(' ', 2 * _depth));
        }
    }

    /// <summary>Writes the <c>id</c> and <c>class</c> of a node.</summary>
    /// <param name="node">The node.</param>
    private void Head(SvgNode node)
    {
        Attribute("id", node.Id);
        Attribute("class", node.Class.IsEmpty ? null : string.Join(' ', node.Class));
    }

    /// <summary>Writes the transform, <c>xml:space</c>, style, conditions, and bindings of an element.</summary>
    /// <param name="element">The element.</param>
    private void Tail(SvgElement element)
    {
        Attribute("transform", element.Transform is { } t ? SvgValueFormatter.Transform(t) : null);
        if (element.Space is { } space)
        {
            _xml.WriteAttributeString("xml", "space", null, SvgKeywords.XmlSpace.ToText(space));
        }

        WriteStyle(element.Style);
        if (element.Extras?.Conditions is { } conditions)
        {
            Attribute("requiredExtensions", conditions.RequiredExtensions);
            Attribute("requiredFeatures", conditions.RequiredFeatures);
            Attribute("systemLanguage", conditions.SystemLanguage);
        }

        if (element.Extras?.Binding is { } binding)
        {
            Binding("x1y1", binding.X1Y1);
            Binding("x2y2", binding.X2Y2);
            Binding("center", binding.Center);
            Binding("xy", binding.Xy);
        }
    }

    /// <summary>Writes the <c>title</c> and <c>desc</c> children of an element, if any.</summary>
    /// <param name="element">The element whose start tag is open.</param>
    /// <returns><see langword="true"/> when a child was written.</returns>
    private bool TitleAndDescription(SvgElement element)
    {
        var any = false;
        if (element.Extras?.Title is { } title)
        {
            Start("title");
            _xml.WriteString(title);
            End(false);
            any = true;
        }

        if (element.Extras?.Desc is { } desc)
        {
            Start("desc");
            _xml.WriteString(desc);
            End(false);
            any = true;
        }

        return any;
    }

    /// <summary>Writes an attribute unless its value is <see langword="null"/>.</summary>
    /// <param name="name">The attribute name.</param>
    /// <param name="value">The value, or <see langword="null"/> to omit.</param>
    private void Attribute(string name, string? value)
    {
        if (value is not null)
        {
            _xml.WriteAttributeString(name, value);
        }
    }

    /// <summary>Writes a position-binding attribute unless its value is <see langword="null"/>.</summary>
    /// <param name="name">The local attribute name.</param>
    /// <param name="value">The value, or <see langword="null"/> to omit.</param>
    private void Binding(string name, string? value)
    {
        if (value is not null)
        {
            _xml.WriteAttributeString("cn", name, CanvasNetNamespace, value);
        }
    }

    /// <summary>Writes an <c>href</c> in the configured spelling.</summary>
    /// <param name="value">The target, or <see langword="null"/> to omit.</param>
    /// <param name="always"><see langword="true"/> to always use the plain SVG 2 spelling (paint server templates).</param>
    private void Href(string? value, bool always = false)
    {
        if (value is null)
        {
            return;
        }

        if (_options.XlinkHref && !always)
        {
            _xml.WriteAttributeString("xlink", "href", XlinkNamespace, value);
        }
        else
        {
            _xml.WriteAttributeString("href", value);
        }
    }

    /// <summary>Writes an optional length attribute.</summary>
    /// <param name="name">The attribute name.</param>
    /// <param name="length">The length, or <see langword="null"/> to omit.</param>
    private void Length(string name, SvgLength? length) =>
        Attribute(name, length is { } l ? SvgValueFormatter.Length(l) : null);

    /// <summary>Writes a length attribute unless it is the default zero.</summary>
    /// <param name="name">The attribute name.</param>
    /// <param name="length">The length.</param>
    private void LengthUnlessDefault(string name, SvgLength length) =>
        Attribute(name, length == default ? null : SvgValueFormatter.Length(length));

    /// <summary>Writes an optional <c>viewBox</c>.</summary>
    /// <param name="viewBox">The view box, or <see langword="null"/> to omit.</param>
    private void ViewBox(SvgViewBox? viewBox) =>
        Attribute("viewBox", viewBox is { } v ? SvgValueFormatter.ViewBox(v) : null);

    /// <summary>Writes a <c>preserveAspectRatio</c> unless it is the default.</summary>
    /// <param name="ratio">The value.</param>
    /// <param name="defaultValue">The value that is omitted.</param>
    private void AspectRatio(SvgAspectRatio ratio, SvgAspectRatio defaultValue) =>
        Attribute("preserveAspectRatio", ratio == defaultValue ? null : SvgValueFormatter.AspectRatio(ratio));

    /// <summary>Writes an optional enumeration attribute.</summary>
    /// <typeparam name="T">The enumeration.</typeparam>
    /// <param name="name">The attribute name.</param>
    /// <param name="value">The value, or <see langword="null"/> to omit.</param>
    /// <param name="table">The keyword table.</param>
    private void Keyword<T>(string name, T? value, SvgKeywords.Table<T> table)
        where T : unmanaged, Enum =>
        Attribute(name, value is { } v ? table.ToText(v) : null);
}
