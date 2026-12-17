using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using DemaConsulting.CanvasNet.Packaging;

namespace DemaConsulting.CanvasNet.Viewer.Imaging;

/// <summary>
///     Where a picture is placed in the drawing: the box of the <c>image</c> element it replaces, in user units.
/// </summary>
/// <param name="X">The <c>x</c> of the box.</param>
/// <param name="Y">The <c>y</c> of the box.</param>
/// <param name="Width">The <c>width</c> of the box; more than zero.</param>
/// <param name="Height">The <c>height</c> of the box; more than zero.</param>
internal readonly record struct SpliceBox(double X, double Y, double Width, double Height);

/// <summary>
///     The element a spliced picture replaces: how the group that takes its place is written in the text of the drawing.
/// </summary>
/// <param name="GroupName">The qualified name of the group element, in the namespace and with the prefix of the <c>image</c> element it replaces (<c>g</c>, or <c>svg:g</c>).</param>
/// <param name="Attributes">
///     The attributes the group carries over from the <c>image</c> element (opacity, transform, class, clip, mask, and so
///     on), as written in the drawing, each with the white space before it; empty for none.
/// </param>
/// <param name="DeclareDefaultNamespace">
///     Whether the group declares the SVG namespace as the default one: <see langword="true"/> when the <c>image</c>
///     element is not written without a prefix in the SVG namespace, so the unprefixed elements of the picture are SVG too.
/// </param>
internal sealed record SpliceHost(string GroupName, string Attributes, bool DeclareDefaultNamespace);

/// <summary>
///     The reason a picture cannot be spliced into a drawing: its SVG is not usable as a picture placed in a box.
/// </summary>
internal sealed class SpliceException : FormatException
{
    /// <summary>
    ///     Initializes a new instance of the <see cref="SpliceException"/> class.
    /// </summary>
    /// <param name="message">Why the picture cannot be spliced.</param>
    public SpliceException(string message)
        : base(message)
    {
    }
}

/// <summary>
///     Splices the SVG of a picture into the text of a drawing in place of the <c>image</c> element that linked it, so the
///     drawing stays one SVG made of vector graphics.
/// </summary>
/// <remarks>
///     <para>
///         <b>What is written.</b> The <c>image</c> element becomes a group that carries over its attributes (opacity,
///         transform, class, clip path, mask, filter, style, and id), and holds a <c>clipPath</c> of the placement and a
///         group that clips to it and maps the <c>viewBox</c> of the picture onto the box of the <c>image</c> element with a
///         <c>translate</c> and a <c>scale</c>, as an SVG reader places the picture: the root <c>preserveAspectRatio</c>
///         of the picture fits its <c>viewBox</c> into its <c>width</c> and <c>height</c>, and the one of the <c>image</c>
///         element (<c>xMidYMid meet</c> when it has none) fits that into the box. The picture is clipped to the box and
///         to its own viewport, as a picture drawn separately is. Text stays <c>text</c>.
///     </para>
///     <para>
///         <b>Isolation.</b> The picture is a separate document in the pixel path, so nothing it inherits comes from the
///         drawing; the group that holds it sets the inherited properties to their initial values (and the picture's own
///         root attributes after them) so that a <c>fill="none"</c> on an ancestor of the <c>image</c> does not reach it.
///         The presentation properties are written as inline <c>style</c>, the classes are renamed, and every property
///         a style sheet of the drawing sets is stated on every element it could reach (<c>inherit</c>, or the initial
///         value of a property that is not inherited), so the style sheets of the drawing do not change the picture;
///         only a rule marked <c>!important</c> still wins in a browser.
///     </para>
///     <para>
///         <b>Placement.</b> The transform of the root of the picture is composed between its <c>viewBox</c> and the
///         placement, and a <c>defer</c> aspect of the <c>image</c> yields to the aspect of the picture's root.
///     </para>
///     <para>
///         <b>Nothing outside the document.</b> A picture with a <c>foreignObject</c>, a link that is not a fragment or a
///         raster <c>data:</c> URI (except that of an <c>a</c> element), or a <c>url()</c> that is not a fragment is
///         refused (see <see cref="CheckSelfContained"/>), so the drawing never loads what it was not shown.
///     </para>
///     <para>
///         <b>Unique ids.</b> Every <c>id</c> of the picture is prefixed, and every reference to one (<c>url(#id)</c> in
///         any attribute, <c>href</c> and <c>xlink:href</c> to <c>#id</c>, and the <c>aria-*</c> lists of ids) is rewritten the
///         same way, so two pictures and the drawing never share an id, even two copies of the same picture. The prefix
///         is chosen by the caller. A <c>style</c> or <c>script</c> element of the picture is dropped (a picture the
///         typed SVG model wrote has none).
///     </para>
///     <para>
///         The class is stateless and thread-safe. The XML reader is the hardened one of the SVG library
///         (<see cref="SafeXml"/>).
///     </para>
/// </remarks>
internal static partial class SvgPictureSplicer
{
    /// <summary>
    ///     The namespace of SVG.
    /// </summary>
    private const string SvgNamespace = "http://www.w3.org/2000/svg";

    /// <summary>
    ///     The namespace of the <c>xmlns</c> attributes.
    /// </summary>
    private const string XmlnsNamespace = "http://www.w3.org/2000/xmlns/";

    /// <summary>
    ///     The most characters a picture may have.
    /// </summary>
    private const int MaxCharacters = 64_000_000;

    /// <summary>
    ///     The inherited properties the group of a picture resets to their initial values, so the drawing around the
    ///     <c>image</c> element does not change how the picture looks: a picture is a separate document.
    /// </summary>
    private static readonly (string Name, string Value)[] InitialValues =
    [
        ("fill", "#000"),
        ("fill-opacity", "1"),
        ("fill-rule", "nonzero"),
        ("stroke", "none"),
        ("stroke-width", "1"),
        ("stroke-opacity", "1"),
        ("stroke-linecap", "butt"),
        ("stroke-linejoin", "miter"),
        ("stroke-miterlimit", "4"),
        ("stroke-dasharray", "none"),
        ("stroke-dashoffset", "0"),
        ("marker-start", "none"),
        ("marker-mid", "none"),
        ("marker-end", "none"),
        ("text-anchor", "start"),
        ("clip-rule", "nonzero"),
        ("image-rendering", "auto"),
        ("font-family", "initial"),
        ("font-size", "initial"),
        ("font-weight", "initial"),
        ("font-style", "initial"),
        ("letter-spacing", "initial"),
        ("word-spacing", "initial"),
        ("line-height", "initial")
    ];

    /// <summary>
    ///     The presentation properties the SVG library cascades, which a picture carries as inline <c>style</c>
    ///     declarations instead of attributes, so that a style sheet of the drawing (which beats an attribute) does not
    ///     override them.
    /// </summary>
    private static readonly HashSet<string> CssProperties = new(StringComparer.Ordinal)
    {
        "fill", "fill-opacity", "fill-rule", "stroke", "stroke-opacity", "stroke-width", "stroke-linecap", "stroke-linejoin",
        "stroke-miterlimit", "stroke-dasharray", "stroke-dashoffset", "opacity", "marker-start", "marker-mid", "marker-end",
        "image-rendering", "font-family", "font-size", "font-weight", "font-style", "line-height", "letter-spacing", "word-spacing",
        "text-anchor", "clip-path", "mask", "filter", "stop-color", "stop-opacity", "overflow", "clip-rule", "baseline-shift"
    };

    /// <summary>
    ///     The elements of a picture that a style rule of the drawing can paint.
    /// </summary>
    private static readonly HashSet<string> DrawingElements = new(StringComparer.Ordinal)
    {
        "g", "a", "switch", "symbol", "use", "path", "rect", "circle", "ellipse", "line", "polyline", "polygon", "text", "tspan", "image"
    };

    /// <summary>
    ///     The elements that take the properties that apply to what is drawn (opacity, clip, mask, filter, blending).
    /// </summary>
    private static readonly HashSet<string> GraphicElements = new(DrawingElements, StringComparer.Ordinal) { "svg", "clipPath", "mask" };

    /// <summary>
    ///     The elements that are drawn where they stand: a <c>symbol</c> is only drawn through a <c>use</c>.
    /// </summary>
    private static readonly HashSet<string> RenderedElements = new(DrawingElements.Where(e => e != "symbol"), StringComparer.Ordinal);

    /// <summary>
    ///     The elements that clip their content by default (<c>overflow</c> is <c>hidden</c> on them).
    /// </summary>
    private static readonly HashSet<string> ClippingElements = new(StringComparer.Ordinal) { "svg", "symbol", "marker", "pattern", "image", "foreignObject" };

    /// <summary>
    ///     The elements that hold text.
    /// </summary>
    private static readonly HashSet<string> TextElements = new(StringComparer.Ordinal) { "text", "tspan", "textPath", "tref" };

    /// <summary>
    ///     The gradient stops.
    /// </summary>
    private static readonly HashSet<string> StopElements = new(StringComparer.Ordinal) { "stop" };

    /// <summary>
    ///     The filter primitives that flood.
    /// </summary>
    private static readonly HashSet<string> FloodElements = new(StringComparer.Ordinal) { "feFlood", "feDropShadow" };

    /// <summary>
    ///     The filter primitives that light.
    /// </summary>
    private static readonly HashSet<string> LightingElements = new(StringComparer.Ordinal) { "feDiffuseLighting", "feSpecularLighting" };

    /// <summary>
    ///     The properties of <see cref="CssProperties"/> that are not inherited, with the value that undoes a rule of the
    ///     drawing that sets them on an element the picture does not set them on, and the elements the value is stated on.
    /// </summary>
    private static readonly Dictionary<string, (string Initial, HashSet<string> Targets)> NotInherited = new(StringComparer.Ordinal)
    {
        ["opacity"] = ("1", GraphicElements),
        ["clip-path"] = ("none", GraphicElements),
        ["mask"] = ("none", GraphicElements),
        ["filter"] = ("none", GraphicElements),
        ["mix-blend-mode"] = ("normal", GraphicElements),
        ["isolation"] = ("auto", GraphicElements),
        ["vector-effect"] = ("none", DrawingElements),
        ["display"] = ("inline", RenderedElements),
        ["overflow"] = ("hidden", ClippingElements),
        ["baseline-shift"] = ("baseline", TextElements),
        ["dominant-baseline"] = ("auto", TextElements),
        ["alignment-baseline"] = ("baseline", TextElements),
        ["text-decoration"] = ("none", TextElements),
        ["stop-color"] = ("black", StopElements),
        ["stop-opacity"] = ("1", StopElements),
        ["flood-color"] = ("black", FloodElements),
        ["flood-opacity"] = ("1", FloodElements),
        ["lighting-color"] = ("white", LightingElements)
    };

    /// <summary>
    ///     The inherited properties the SVG library does not cascade (or does not model) that a picture still resets on its
    ///     group, and states as <c>inherit</c> where a rule of the drawing sets them, with their initial values.
    /// </summary>
    private static readonly Dictionary<string, string> ExtraInherited = new(StringComparer.Ordinal)
    {
        ["visibility"] = "visible",
        ["color"] = "black",
        ["paint-order"] = "normal",
        ["shape-rendering"] = "auto",
        ["text-rendering"] = "auto",
        ["font-stretch"] = "normal",
        ["font-variant"] = "normal",
        ["direction"] = "ltr",
        ["writing-mode"] = "horizontal-tb",
        ["white-space"] = "normal"
    };

    /// <summary>
    ///     The elements a property that is inherited is stated on: those that paint, and the containers whose children
    ///     inherit from them (a marker, a pattern, a clip path, a mask, and <c>defs</c>).
    /// </summary>
    private static readonly HashSet<string> InheritedTargets = new(StringComparer.Ordinal)
    {
        "g", "a", "switch", "symbol", "use", "path", "rect", "circle", "ellipse", "line", "polyline", "polygon", "text", "tspan", "image",
        "textPath", "tref", "svg", "marker", "pattern", "clipPath", "mask", "defs"
    };

    /// <summary>
    ///     A <c>style</c> element of a drawing: its text, with or without a CDATA section.
    /// </summary>
    private static readonly Regex StyleElement = new(
        @"<style\b[^>]*>(?<text>.*?)</style\s*>",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1));

    /// <summary>
    ///     The name of a declaration in a style sheet: it follows a brace or a semicolon.
    /// </summary>
    private static readonly Regex DeclarationName = new(
        @"[{;]\s*(?<name>[A-Za-z-]+)\s*:",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1));

    /// <summary>
    ///     The properties whose value is a length that CSS (unlike an attribute) does not accept as a bare number.
    /// </summary>
    private static readonly HashSet<string> LengthProperties = new(StringComparer.Ordinal)
    {
        "font-size", "letter-spacing", "word-spacing", "baseline-shift"
    };

    /// <summary>
    ///     The attributes of the root of a picture that are not carried to the group that holds it: they place or size the
    ///     picture, declare namespaces, or describe the document.
    /// </summary>
    private static readonly HashSet<string> RootOnlyAttributes = new(StringComparer.Ordinal)
    {
        "width", "height", "viewBox", "preserveAspectRatio", "x", "y", "version", "baseProfile", "transform", "contentScriptType",
        "contentStyleType", "zoomAndPan"
    };

    /// <summary>
    ///     The attributes that hold a space-separated list of ids.
    /// </summary>
    private static readonly HashSet<string> IdListAttributes = new(StringComparer.Ordinal)
    {
        "aria-labelledby", "aria-describedby", "aria-controls", "aria-owns", "aria-flowto", "aria-details", "aria-errormessage",
        "aria-activedescendant"
    };

    /// <summary>
    ///     The pattern of a reference to an id in a value: <c>url(#id)</c>, with or without quotes.
    /// </summary>
    private static readonly Regex UrlReference = new(
        "url\\(\\s*(?<quote>['\"]?)#(?<id>[^)'\"\\s]+)\\k<quote>\\s*\\)",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase,
        TimeSpan.FromSeconds(1));

    /// <summary>
    ///     The pattern of a length: a number and a unit of letters or a percent sign.
    /// </summary>
    private static readonly Regex LengthPattern = new(
        "^(?<number>[+-]?(?:[0-9]+\\.?[0-9]*|\\.[0-9]+)(?:[eE][+-]?[0-9]+)?)\\s*(?<unit>[a-zA-Z%]*)$",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1));

    /// <summary>
    ///     Splices a picture into the box of an <c>image</c> element.
    /// </summary>
    /// <param name="svg">The SVG text of the picture: a document whose root is <c>svg</c>.</param>
    /// <param name="box">The box of the <c>image</c> element, in user units.</param>
    /// <param name="preserveAspectRatio">The <c>preserveAspectRatio</c> of the <c>image</c> element, or <see langword="null"/> for <c>xMidYMid meet</c>.</param>
    /// <param name="idPrefix">The prefix of every id of the picture; it must start with a letter and be unique in the drawing.</param>
    /// <param name="host">The element that is replaced.</param>
    /// <param name="hostProperties">The properties the style sheets of the drawing set (see <see cref="FindHostProperties"/>), or <see langword="null"/> for none.</param>
    /// <returns>The text of the group that replaces the <c>image</c> element.</returns>
    /// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
    /// <exception cref="SpliceException">Thrown when the picture cannot be placed: it is not an SVG document, has no size, or sizes it in units that need a context (a percentage).</exception>
    public static string Splice(string svg, SpliceBox box, string? preserveAspectRatio, string idPrefix, SpliceHost host, IReadOnlySet<string>? hostProperties = null)
    {
        ArgumentNullException.ThrowIfNull(svg);
        ArgumentException.ThrowIfNullOrEmpty(idPrefix);
        ArgumentNullException.ThrowIfNull(host);
        if (!(box.Width > 0) || !(box.Height > 0) || !double.IsFinite(box.X) || !double.IsFinite(box.Y) || !double.IsFinite(box.Width)
            || !double.IsFinite(box.Height))
        {
            throw new SpliceException("the placement box has no usable size");
        }

        using var stream = new MemoryStream(new UTF8Encoding(false).GetBytes(svg), false);
        XmlReader reader;
        try
        {
            reader = SafeXml.CreateReader(stream, MaxCharacters);
        }
        catch (ArgumentOutOfRangeException ex)
        {
            throw new SpliceException(ex.Message);
        }

        using (reader)
        {
            try
            {
                return SpliceCore(reader, box, preserveAspectRatio, idPrefix, host, hostProperties ?? new HashSet<string>());
            }
            catch (XmlException ex)
            {
                throw new SpliceException($"the picture is not well-formed SVG: {ex.Message}");
            }
        }
    }

    /// <summary>
    ///     Checks that a picture can be spliced into some box: its root is <c>svg</c> and its size is known, without
    ///     reading the rest of it.
    /// </summary>
    /// <param name="svg">The SVG text of the picture.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="svg"/> is <see langword="null"/>.</exception>
    /// <exception cref="SpliceException">Thrown when the picture cannot be placed, for the reasons of <see cref="Splice"/>.</exception>
    public static void Validate(string svg)
    {
        ArgumentNullException.ThrowIfNull(svg);
        using var stream = new MemoryStream(new UTF8Encoding(false).GetBytes(svg), false);
        using var reader = SafeXml.CreateReader(stream, MaxCharacters);
        try
        {
            reader.MoveToContent();
            if (reader.NodeType != XmlNodeType.Element || reader.LocalName != "svg" || reader.NamespaceURI != SvgNamespace)
            {
                throw new SpliceException("the root element of the picture is not svg");
            }

            _ = Map(
                reader.GetAttribute("viewBox"),
                reader.GetAttribute("width"),
                reader.GetAttribute("height"),
                reader.GetAttribute("preserveAspectRatio"),
                new SpliceBox(0, 0, 100, 100),
                null);
        }
        catch (XmlException ex)
        {
            throw new SpliceException($"the picture is not well-formed SVG: {ex.Message}");
        }
    }

    /// <summary>
    ///     Splices the picture a reader holds.
    /// </summary>
    /// <param name="reader">The reader, before the root.</param>
    /// <param name="box">The box.</param>
    /// <param name="preserveAspectRatio">The <c>preserveAspectRatio</c> of the <c>image</c> element.</param>
    /// <param name="idPrefix">The id prefix.</param>
    /// <param name="host">The element that is replaced.</param>
    /// <param name="hostProperties">The properties the style sheets of the drawing set.</param>
    /// <returns>The text of the replacement group.</returns>
    /// <exception cref="SpliceException">Thrown when the picture cannot be placed.</exception>
    private static string SpliceCore(XmlReader reader, SpliceBox box, string? preserveAspectRatio, string idPrefix, SpliceHost host, IReadOnlySet<string> hostProperties)
    {
        // The root: its size and viewBox decide the mapping, and its other attributes go on the group of the picture
        reader.MoveToContent();
        if (reader.NodeType != XmlNodeType.Element || reader.LocalName != "svg" || reader.NamespaceURI != SvgNamespace)
        {
            throw new SpliceException("the root element of the picture is not svg");
        }

        var root = new List<(string Name, string Value)>();
        var declarations = new List<(string Name, string Value)>();
        string? viewBox = null, width = null, height = null, rootAspect = null, rootTransform = null;
        for (var more = reader.MoveToFirstAttribute(); more; more = reader.MoveToNextAttribute())
        {
            if (reader.NamespaceURI == XmlnsNamespace || reader.Name == "xmlns")
            {
                declarations.Add((reader.Name, reader.Value));
                continue;
            }

            RejectExternalValue(reader.LocalName, reader.NamespaceURI, reader.Value, "svg");
            switch (reader.Name)
            {
                case "viewBox": viewBox = reader.Value; break;
                case "width": width = reader.Value; break;
                case "height": height = reader.Value; break;
                case "preserveAspectRatio": rootAspect = reader.Value; break;
                case "transform": rootTransform = reader.Value; break;
            }

            if (reader.NamespaceURI.Length == 0 && RootOnlyAttributes.Contains(reader.Name))
            {
                continue;
            }

            root.Add((reader.Name, reader.Value));
        }

        reader.MoveToElement();
        var isEmpty = reader.IsEmptyElement;
        var mapping = Map(viewBox, width, height, rootAspect, box, preserveAspectRatio, rootTransform);

        // The group of the picture states its presentation as inline style, which a style sheet of the drawing does not
        // override (short of !important): the initial values, then the root's own attributes
        var rootStyle = new List<(string Name, string Value)>(InitialValues);
        rootStyle.AddRange(ExtraInherited.Select(e => (e.Key, e.Value)));
        var rootAttributes = new List<(string Name, string Value)> { ("visibility", "visible") };
        string? rootInlineStyle = null;
        foreach (var (name, value) in root)
        {
            var rewritten = Rewrite(name, value, idPrefix);
            if (name == "style")
            {
                rootInlineStyle = rewritten;
            }
            else if (name == "class")
            {
                SetDeclaration(rootAttributes, name, PrefixClasses(rewritten, idPrefix));
            }
            else if (CssProperties.Contains(name))
            {
                SetDeclaration(rootStyle, name, rewritten);
            }
            else
            {
                SetDeclaration(rootAttributes, name, rewritten);
                if (IsCovered(name))
                {
                    SetDeclaration(rootStyle, name, rewritten);
                }
            }
        }

        MergeStyle(rootStyle, rootInlineStyle);
        Protect(rootStyle, "g", hostProperties);

        // The content of the root, with its ids prefixed
        var content = new StringBuilder();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (name, value) in rootAttributes)
        {
            if (name is "id" or "xml:id")
            {
                ids.Add(value);
            }
        }

        if (!isEmpty)
        {
            WriteContent(reader, content, idPrefix, hostProperties, ids);
        }

        // The id of the clip path is one the picture does not use
        var clipId = idPrefix + "clip";
        var suffix = 0;
        while (ids.Contains(clipId))
        {
            suffix++;
            clipId = string.Create(CultureInfo.InvariantCulture, $"{idPrefix}clip{suffix}");
        }

        var xml = new StringBuilder(content.Length + 512);
        xml.Append('<').Append(host.GroupName);
        if (host.DeclareDefaultNamespace && !Declares(host.Attributes, "xmlns"))
        {
            xml.Append(" xmlns=\"").Append(SvgNamespace).Append('"');
        }

        // A prefix is used by the content and by the attributes of the root that the group of the picture carries
        var body = content.ToString() + " " + string.Join(' ', rootAttributes.Select(a => a.Name));
        foreach (var (name, value) in declarations)
        {
            // The default namespace is declared above (or already holds); a prefix is declared once, unless the element has
            // it already, and only when the picture uses it
            if (name != "xmlns" && !Declares(host.Attributes, name) && body.Contains(name["xmlns:".Length..] + ":", StringComparison.Ordinal))
            {
                xml.Append(' ').Append(name).Append("=\"").Append(EscapeAttribute(value)).Append('"');
            }
        }

        xml.Append(host.Attributes).Append('>');
        xml.Append("<clipPath id=\"").Append(clipId).Append("\"><rect x=\"").Append(Number(mapping.Clip.X)).Append("\" y=\"")
            .Append(Number(mapping.Clip.Y)).Append("\" width=\"").Append(Number(mapping.Clip.Width)).Append("\" height=\"")
            .Append(Number(mapping.Clip.Height)).Append("\"/></clipPath>");
        var clipStyle = new List<(string Name, string Value)> { ("clip-path", $"url(#{clipId})") };
        Protect(clipStyle, "g", hostProperties);
        xml.Append("<g style=\"").Append(EscapeAttribute(BuildStyle(clipStyle))).Append("\"><g");
        foreach (var (name, value) in rootAttributes)
        {
            xml.Append(' ').Append(name).Append("=\"").Append(EscapeAttribute(value)).Append('"');
        }

        xml.Append(" style=\"").Append(EscapeAttribute(BuildStyle(rootStyle))).Append("\" transform=\"").Append(mapping.Transform).Append("\">").Append(content).Append("</g></g></").Append(host.GroupName).Append('>');
        return xml.ToString();
    }

    /// <summary>
    ///     Tells whether the raw attributes of an element declare a namespace prefix.
    /// </summary>
    /// <param name="attributes">The attributes as written, each with its leading white space.</param>
    /// <param name="declaration">The name of the declaration, <c>xmlns:prefix</c>.</param>
    /// <returns><see langword="true"/> when the text has an attribute of that name.</returns>
    private static bool Declares(string attributes, string declaration)
    {
        return attributes.Contains(" " + declaration + "=", StringComparison.Ordinal)
               || attributes.Contains("\n" + declaration + "=", StringComparison.Ordinal)
               || attributes.Contains("\t" + declaration + "=", StringComparison.Ordinal)
               || attributes.Contains(" " + declaration + " =", StringComparison.Ordinal);
    }

    /// <summary>
    ///     Writes the content of the root element: its children, with ids and references prefixed.
    /// </summary>
    /// <param name="reader">The reader on the start tag of the root.</param>
    /// <param name="output">Where the text goes.</param>
    /// <param name="prefix">The id prefix.</param>
    /// <param name="hostProperties">The properties the style sheets of the drawing set.</param>
    /// <param name="ids">Receives every id of the content, as written (prefixed).</param>
    private static void WriteContent(XmlReader reader, StringBuilder output, string prefix, IReadOnlySet<string> hostProperties, HashSet<string> ids)
    {
        var rootDepth = reader.Depth;
        var more = reader.Read();
        while (more && !(reader.NodeType == XmlNodeType.EndElement && reader.Depth == rootDepth))
        {
            // A style sheet or a script of a picture is not carried (the picture's own style was resolved when it was
            // written); Skip leaves the reader on the node after the element, which is handled without another read
            if (reader.NodeType == XmlNodeType.Element && reader.LocalName is "style" or "script" && reader.NamespaceURI == SvgNamespace)
            {
                reader.Skip();
                more = !reader.EOF;
                continue;
            }

            if (reader.NodeType == XmlNodeType.Element)
            {
                WriteElement(reader, output, prefix, hostProperties, ids);
            }
            else
            {
                WriteLeaf(reader, output);
            }

            more = reader.Read();
        }
    }

    /// <summary>
    ///     Writes a start tag (or an empty element) with its attributes rewritten: ids prefixed, classes renamed so a class
    ///     selector of the drawing cannot match, and the presentation properties as an inline <c>style</c>.
    /// </summary>
    /// <param name="reader">The reader, on the element.</param>
    /// <param name="output">Where the text goes.</param>
    /// <param name="prefix">The id prefix.</param>
    /// <param name="hostProperties">The properties the style sheets of the drawing set.</param>
    /// <param name="ids">Receives every id of the element, as written (prefixed).</param>
    private static void WriteElement(XmlReader reader, StringBuilder output, string prefix, IReadOnlySet<string> hostProperties, HashSet<string> ids)
    {
        var isSvg = reader.NamespaceURI == SvgNamespace;
        var local = reader.LocalName;
        if (isSvg && local == "foreignObject")
        {
            throw new SpliceException("it holds a foreignObject element, which can load what the picture does not hold");
        }

        output.Append('<').Append(reader.Name);
        var empty = reader.IsEmptyElement;
        var declarations = new List<(string Name, string Value)>();
        string? inlineStyle = null;
        for (var more = reader.MoveToFirstAttribute(); more; more = reader.MoveToNextAttribute())
        {
            // A declaration is written as it is; every other value may hold an id or a reference to one
            if (reader.NamespaceURI == XmlnsNamespace || reader.Name == "xmlns")
            {
                output.Append(' ').Append(reader.Name).Append("=\"").Append(EscapeAttribute(reader.Value)).Append('"');
                continue;
            }

            var value = Rewrite(reader.Name, reader.Value, prefix);
            if (reader.Name is "id" or "xml:id")
            {
                ids.Add(value);
            }
            RejectExternalValue(reader.LocalName, reader.NamespaceURI, reader.Value, isSvg ? local : string.Empty);
            if (isSvg && reader.NamespaceURI.Length == 0 && reader.Name == "style")
            {
                inlineStyle = value;
                continue;
            }

            if (isSvg && reader.NamespaceURI.Length == 0 && CssProperties.Contains(reader.Name))
            {
                SetDeclaration(declarations, reader.Name, value);
                continue;
            }

            if (isSvg && reader.NamespaceURI.Length == 0 && hostProperties.Contains(reader.Name) && IsCovered(reader.Name))
            {
                // An attribute of a property the SVG library reads as an attribute: written as style too, where a rule of the
                // drawing for it would win over the attribute
                SetDeclaration(declarations, reader.Name, value);
            }

            if (reader.NamespaceURI.Length == 0 && reader.Name == "class")
            {
                value = PrefixClasses(value, prefix);
            }

            output.Append(' ').Append(reader.Name).Append("=\"").Append(EscapeAttribute(value)).Append('"');
        }

        reader.MoveToElement();
        if (isSvg)
        {
            MergeStyle(declarations, inlineStyle);
            Protect(declarations, local, hostProperties);
            if (declarations.Count > 0)
            {
                output.Append(" style=\"").Append(EscapeAttribute(BuildStyle(declarations))).Append('"');
            }
        }
        else if (inlineStyle is not null)
        {
            output.Append(" style=\"").Append(EscapeAttribute(inlineStyle)).Append('"');
        }

        output.Append(empty ? "/>" : ">");
    }

    /// <summary>
    ///     Sets a declaration, replacing an earlier one of the same name.
    /// </summary>
    /// <param name="declarations">The declarations in order.</param>
    /// <param name="name">The property.</param>
    /// <param name="value">The value.</param>
    private static void SetDeclaration(List<(string Name, string Value)> declarations, string name, string value)
    {
        var index = declarations.FindIndex(d => d.Name == name);
        if (index >= 0)
        {
            declarations[index] = (name, value);
        }
        else
        {
            declarations.Add((name, value));
        }
    }

    /// <summary>
    ///     Adds the declarations of a <c>style</c> attribute; they win over the presentation attributes already collected.
    /// </summary>
    /// <param name="declarations">The declarations in order.</param>
    /// <param name="style">The text of the <c>style</c> attribute, or <see langword="null"/>.</param>
    private static void MergeStyle(List<(string Name, string Value)> declarations, string? style)
    {
        if (string.IsNullOrWhiteSpace(style))
        {
            return;
        }

        foreach (var part in style.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var colon = part.IndexOf(':', StringComparison.Ordinal);
            if (colon > 0)
            {
                SetDeclaration(declarations, part[..colon].Trim(), part[(colon + 1)..].Trim());
            }
        }
    }

    /// <summary>
    ///     Tells whether a property is one a style sheet of the drawing can set that the picture protects its elements from.
    /// </summary>
    /// <param name="name">The property.</param>
    /// <returns><see langword="true"/> for a property of <see cref="CssProperties"/>, <see cref="ExtraInherited"/>, or <see cref="NotInherited"/>.</returns>
    private static bool IsCovered(string name)
    {
        return CssProperties.Contains(name) || ExtraInherited.ContainsKey(name) || NotInherited.ContainsKey(name);
    }

    /// <summary>
    ///     Adds, for every property a style sheet of the drawing sets, a declaration that the picture does not make itself, so
    ///     the rule of the drawing cannot reach the element: an inherited property takes <c>inherit</c> (the group of the
    ///     picture states every one of them, so the value is the picture's own), and a property that is not inherited takes
    ///     its initial value, on the elements it applies to.
    /// </summary>
    /// <param name="declarations">The declarations of the element.</param>
    /// <param name="local">The local name of the element, in the SVG namespace.</param>
    /// <param name="hostProperties">The properties the style sheets of the drawing set.</param>
    private static void Protect(List<(string Name, string Value)> declarations, string local, IReadOnlySet<string> hostProperties)
    {
        foreach (var property in hostProperties)
        {
            if (declarations.Exists(d => d.Name == property))
            {
                continue;
            }

            if (NotInherited.TryGetValue(property, out var spec))
            {
                if (spec.Targets.Contains(local))
                {
                    declarations.Add((property, spec.Initial));
                }
            }
            else if (InheritedTargets.Contains(local) && IsCovered(property))
            {
                declarations.Add((property, "inherit"));
            }
        }
    }

    /// <summary>
    ///     Writes declarations as the text of a <c>style</c> attribute.
    /// </summary>
    /// <param name="declarations">The declarations.</param>
    /// <returns>The text.</returns>
    private static string BuildStyle(List<(string Name, string Value)> declarations)
    {
        return string.Join(';', declarations.Select(d => d.Name + ":" + (LengthProperties.Contains(d.Name) && IsNumber(d.Value) ? d.Value + "px" : d.Value)));
    }

    /// <summary>
    ///     Tells whether a value is a bare number.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns><see langword="true"/> for a number without a unit.</returns>
    private static bool IsNumber(string value)
    {
        return double.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _);
    }

    /// <summary>
    ///     Renames the classes of an element so that a class selector of the drawing cannot match it.
    /// </summary>
    /// <param name="classes">The value of <c>class</c>.</param>
    /// <param name="prefix">The id prefix.</param>
    /// <returns>The classes, each with the prefix.</returns>
    private static string PrefixClasses(string classes, string prefix)
    {
        return string.Join(' ', classes.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(c => prefix + c));
    }

    /// <summary>
    ///     Finds the presentation properties the style sheets of a drawing set.
    /// </summary>
    /// <param name="svg">The text of the drawing.</param>
    /// <returns>The properties of the style sheets that the picture carries as style (the <c>font</c> shorthand as its parts).</returns>
    public static IReadOnlySet<string> FindHostProperties(string svg)
    {
        ArgumentNullException.ThrowIfNull(svg);
        var found = new HashSet<string>(StringComparer.Ordinal);
        if (!svg.Contains("<style", StringComparison.OrdinalIgnoreCase))
        {
            return found;
        }

        foreach (Match sheet in StyleElement.Matches(svg))
        {
            foreach (Match declaration in DeclarationName.Matches(sheet.Groups["text"].Value))
            {
                var name = declaration.Groups["name"].Value.ToLowerInvariant();
                if (name == "font")
                {
                    found.UnionWith(["font-family", "font-size", "font-weight", "font-style", "line-height"]);
                }
                else if (name == "all")
                {
                    found.UnionWith(CssProperties);
                    found.UnionWith(ExtraInherited.Keys);
                    found.UnionWith(NotInherited.Keys);
                }
                else if (name == "marker")
                {
                    found.UnionWith(["marker-start", "marker-mid", "marker-end"]);
                }
                else if (IsCovered(name))
                {
                    found.Add(name);
                }
            }
        }

        return found;
    }

    /// <summary>
    ///     Writes a node that is not a start tag: an end tag, text, or white space; comments and instructions are dropped.
    /// </summary>
    /// <param name="reader">The reader.</param>
    /// <param name="output">Where the text goes.</param>
    private static void WriteLeaf(XmlReader reader, StringBuilder output)
    {
        switch (reader.NodeType)
        {
            case XmlNodeType.EndElement:
                output.Append("</").Append(reader.Name).Append('>');
                break;
            case XmlNodeType.Text:
            case XmlNodeType.CDATA:
            case XmlNodeType.Whitespace:
            case XmlNodeType.SignificantWhitespace:
                output.Append(EscapeText(reader.Value));
                break;
        }
    }

    /// <summary>
    ///     Rewrites the value of an attribute so that every id it holds or refers to carries the prefix.
    /// </summary>
    /// <param name="name">The attribute name as written.</param>
    /// <param name="value">The value.</param>
    /// <param name="prefix">The id prefix.</param>
    /// <returns>The value with the ids prefixed: an <c>id</c>, a same-document <c>href</c>, a <c>url(#id)</c>, or a list of ids.</returns>
    internal static string Rewrite(string name, string value, string prefix)
    {
        var local = name.Contains(':', StringComparison.Ordinal) ? name[(name.IndexOf(':', StringComparison.Ordinal) + 1)..] : name;
        if (name is "id" or "xml:id")
        {
            return prefix + value;
        }

        if (local == "href" && value.StartsWith('#'))
        {
            return "#" + prefix + value[1..];
        }

        if (IdListAttributes.Contains(name))
        {
            return string.Join(' ', value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(id => prefix + id));
        }

        return value.Contains("url(", StringComparison.OrdinalIgnoreCase)
            ? UrlReference.Replace(value, match => $"url({match.Groups["quote"].Value}#{prefix}{match.Groups["id"].Value}{match.Groups["quote"].Value})")
            : value;
    }

    /// <summary>
    ///     The placement of a picture: the transform of its content and the region that is visible.
    /// </summary>
    /// <param name="Transform">The value of the <c>transform</c> attribute.</param>
    /// <param name="Clip">The clip rectangle in the user space of the <c>image</c> element.</param>
    private sealed record Mapping(string Transform, SpliceBox Clip);

    /// <summary>
    ///     Computes how a picture is placed in a box.
    /// </summary>
    /// <param name="viewBox">The <c>viewBox</c> of the root, or <see langword="null"/>.</param>
    /// <param name="width">The <c>width</c> of the root, or <see langword="null"/>.</param>
    /// <param name="height">The <c>height</c> of the root, or <see langword="null"/>.</param>
    /// <param name="rootAspect">The <c>preserveAspectRatio</c> of the root, or <see langword="null"/>.</param>
    /// <param name="box">The box of the <c>image</c> element.</param>
    /// <param name="imageAspect">The <c>preserveAspectRatio</c> of the <c>image</c> element, or <see langword="null"/>.</param>
    /// <param name="rootTransform">The <c>transform</c> of the root, or <see langword="null"/>.</param>
    /// <returns>The placement.</returns>
    /// <exception cref="SpliceException">Thrown when the picture has no size or one that needs a context, or has a transform that is not valid.</exception>
    private static Mapping Map(
        string? viewBox, string? width, string? height, string? rootAspect, SpliceBox box, string? imageAspect, string? rootTransform = null)
    {
        // The viewBox is the picture's own coordinate system; without one the picture is as large as its width and height
        double? declaredWidth = null, declaredHeight = null;
        if (width is not null)
        {
            if (!TryParseLength(width, out var w))
            {
                throw new SpliceException($"the width '{width}' of the picture needs a context to be resolved");
            }

            declaredWidth = w;
        }

        if (height is not null)
        {
            if (!TryParseLength(height, out var h))
            {
                throw new SpliceException($"the height '{height}' of the picture needs a context to be resolved");
            }

            declaredHeight = h;
        }

        double vbX = 0, vbY = 0, vbW, vbH;
        if (viewBox is not null)
        {
            var numbers = viewBox.Split([' ', ',', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
            if (numbers.Length != 4
                || !double.TryParse(numbers[0], NumberStyles.Float, CultureInfo.InvariantCulture, out vbX)
                || !double.TryParse(numbers[1], NumberStyles.Float, CultureInfo.InvariantCulture, out vbY)
                || !double.TryParse(numbers[2], NumberStyles.Float, CultureInfo.InvariantCulture, out vbW)
                || !double.TryParse(numbers[3], NumberStyles.Float, CultureInfo.InvariantCulture, out vbH)
                || !(vbW > 0) || !(vbH > 0) || !double.IsFinite(vbX + vbY + vbW + vbH))
            {
                throw new SpliceException($"the viewBox '{viewBox}' of the picture is not usable");
            }
        }
        else if (declaredWidth is > 0 && declaredHeight is > 0)
        {
            vbW = declaredWidth.Value;
            vbH = declaredHeight.Value;
        }
        else
        {
            throw new SpliceException("the picture has neither a viewBox nor a width and a height");
        }

        // The viewport of the picture: its width and height, or the size of its viewBox when it gives one side or none
        var viewportWidth = declaredWidth ?? (declaredHeight is { } dh ? dh * vbW / vbH : vbW);
        var viewportHeight = declaredHeight ?? (declaredWidth is { } dw ? dw * vbH / vbW : vbH);
        if (!(viewportWidth > 0) || !(viewportHeight > 0) || !double.IsFinite(viewportWidth + viewportHeight))
        {
            throw new SpliceException("the picture has no usable size");
        }

        // Step 1: the viewBox into the viewport of the picture; step 2: the viewport into the box of the image element. A
        // preserveAspectRatio of "defer" on the image element yields to the one of the picture's root when it has one
        var first = Fit(vbW, vbH, viewportWidth, viewportHeight, rootAspect);
        var second = Fit(viewportWidth, viewportHeight, box.Width, box.Height, ResolveDefer(imageAspect, rootAspect));

        // The transform of the root (SVG 2) lies between the two: it transforms the viewport the viewBox was fitted into
        var transform = rootTransform is null ? null : CheckTransform(rootTransform);

        // x_box = box.X + second.Tx + second.Sx * (first.Tx + first.Sx * (x - vbX))
        var sx = first.Sx * second.Sx;
        var sy = first.Sy * second.Sy;
        var tx = box.X + second.Tx + (second.Sx * (first.Tx - (first.Sx * vbX)));
        var ty = box.Y + second.Ty + (second.Sy * (first.Ty - (first.Sy * vbY)));
        if (transform is not null)
        {
            // placement, then the root transform, then the viewBox into the viewport; the picture is clipped to the box only
            var outer = FormatTransform(box.X + second.Tx, box.Y + second.Ty, second.Sx, second.Sy);
            var inner = FormatTransform(first.Tx - (first.Sx * vbX), first.Ty - (first.Sy * vbY), first.Sx, first.Sy);
            return new Mapping($"{outer} {transform} {inner}", box);
        }

        // What is visible: the viewBox as placed, inside the viewport of the picture, inside the box
        var left = Math.Max(0, first.Tx);
        var top = Math.Max(0, first.Ty);
        var right = Math.Min(viewportWidth, first.Tx + (first.Sx * vbW));
        var bottom = Math.Min(viewportHeight, first.Ty + (first.Sy * vbH));
        var clipLeft = Math.Max(box.X, box.X + second.Tx + (second.Sx * left));
        var clipTop = Math.Max(box.Y, box.Y + second.Ty + (second.Sy * top));
        var clipRight = Math.Min(box.X + box.Width, box.X + second.Tx + (second.Sx * right));
        var clipBottom = Math.Min(box.Y + box.Height, box.Y + second.Ty + (second.Sy * bottom));
        if (!(clipRight > clipLeft) || !(clipBottom > clipTop))
        {
            throw new SpliceException("the picture has no visible area in its box");
        }

        return new Mapping(
            FormatTransform(tx, ty, sx, sy),
            new SpliceBox(clipLeft, clipTop, clipRight - clipLeft, clipBottom - clipTop));
    }

    /// <summary>
    ///     A fit of a source rectangle into a destination: <c>x' = tx + sx * x</c>.
    /// </summary>
    /// <param name="Sx">The horizontal scale.</param>
    /// <param name="Sy">The vertical scale.</param>
    /// <param name="Tx">The horizontal offset.</param>
    /// <param name="Ty">The vertical offset.</param>
    private readonly record struct FitResult(double Sx, double Sy, double Tx, double Ty);

    /// <summary>
    ///     Fits a rectangle at the origin into a destination by a <c>preserveAspectRatio</c> value.
    /// </summary>
    /// <param name="sourceWidth">The width of the source.</param>
    /// <param name="sourceHeight">The height of the source.</param>
    /// <param name="destinationWidth">The width of the destination.</param>
    /// <param name="destinationHeight">The height of the destination.</param>
    /// <param name="aspect">The <c>preserveAspectRatio</c> value, or <see langword="null"/> for <c>xMidYMid meet</c>; an unknown value is the default too.</param>
    /// <returns>The scales and the offsets that place the source in the destination, whose own origin is at zero.</returns>
    private static FitResult Fit(double sourceWidth, double sourceHeight, double destinationWidth, double destinationHeight, string? aspect)
    {
        var (align, slice) = ParseAspect(aspect);
        var scaleX = destinationWidth / sourceWidth;
        var scaleY = destinationHeight / sourceHeight;
        if (align == "none")
        {
            return new FitResult(scaleX, scaleY, 0, 0);
        }

        var scale = slice ? Math.Max(scaleX, scaleY) : Math.Min(scaleX, scaleY);
        var spareX = destinationWidth - (sourceWidth * scale);
        var spareY = destinationHeight - (sourceHeight * scale);
        return new FitResult(scale, scale, Offset(align[..4], spareX), Offset(align[4..], spareY));
    }

    /// <summary>
    ///     Gets the offset an alignment gives along one axis.
    /// </summary>
    /// <param name="align">The alignment of the axis: <c>xMin</c>, <c>xMid</c>, <c>xMax</c>, <c>YMin</c>, <c>YMid</c>, or <c>YMax</c>.</param>
    /// <param name="spare">The room left along the axis.</param>
    /// <returns>Zero for a minimum alignment, all the room for a maximum one, and half of it for the middle.</returns>
    private static double Offset(string align, double spare)
    {
        if (align.EndsWith("Min", StringComparison.Ordinal))
        {
            return 0;
        }

        return align.EndsWith("Max", StringComparison.Ordinal) ? spare : spare / 2;
    }

    /// <summary>
    ///     Reads a <c>preserveAspectRatio</c> value.
    /// </summary>
    /// <param name="aspect">The value, or <see langword="null"/>.</param>
    /// <returns>The alignment (<c>none</c> or <c>xMidYMid</c> and the like) and whether the picture is sliced instead of met; an unknown value gives <c>xMidYMid</c> and <see langword="false"/>.</returns>
    internal static (string Align, bool Slice) ParseAspect(string? aspect)
    {
        var tokens = (aspect ?? string.Empty).Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries).ToList();
        if (tokens.Count > 0 && tokens[0] == "defer")
        {
            tokens.RemoveAt(0);
        }

        var known = new[] { "none", "xMinYMin", "xMidYMin", "xMaxYMin", "xMinYMid", "xMidYMid", "xMaxYMid", "xMinYMax", "xMidYMax", "xMaxYMax" };
        if (tokens.Count is < 1 or > 2 || !known.Contains(tokens[0], StringComparer.Ordinal) || (tokens.Count == 2 && tokens[1] is not ("meet" or "slice")))
        {
            return ("xMidYMid", false);
        }

        return (tokens[0], tokens.Count == 2 && tokens[1] == "slice");
    }

    /// <summary>
    ///     Reads a length of the root element in user units.
    /// </summary>
    /// <param name="text">The length, a number with an optional absolute unit.</param>
    /// <param name="pixels">The length in user units.</param>
    /// <returns><see langword="true"/> for a finite number with no unit or <c>px</c>, <c>pt</c>, <c>pc</c>, <c>in</c>, <c>cm</c>, <c>mm</c>, or <c>Q</c>; <see langword="false"/> for a percentage, a font-relative unit, and anything else.</returns>
    internal static bool TryParseLength(string text, out double pixels)
    {
        pixels = 0;
        var match = LengthPattern.Match(text.Trim());
        if (!match.Success)
        {
            return false;
        }

        var factor = match.Groups["unit"].Value switch
        {
            "" or "px" => 1.0,
            "pt" => 4.0 / 3,
            "pc" => 16.0,
            "in" => 96.0,
            "cm" => 96.0 / 2.54,
            "mm" => 96.0 / 25.4,
            "Q" => 96.0 / 101.6,
            _ => double.NaN
        };
        if (double.IsNaN(factor) || !double.TryParse(match.Groups["number"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
            || !double.IsFinite(number))
        {
            return false;
        }

        pixels = number * factor;
        return true;
    }

    /// <summary>
    ///     Formats a <c>transform</c> of a translation and a scale.
    /// </summary>
    /// <param name="tx">The horizontal offset.</param>
    /// <param name="ty">The vertical offset.</param>
    /// <param name="sx">The horizontal scale.</param>
    /// <param name="sy">The vertical scale.</param>
    /// <returns>For example <c>translate(10 20) scale(2)</c>; an identity part is left out.</returns>
    private static string FormatTransform(double tx, double ty, double sx, double sy)
    {
        var parts = new List<string>();
        if (Number(tx) != "0" || Number(ty) != "0")
        {
            parts.Add($"translate({Number(tx)} {Number(ty)})");
        }

        if (Number(sx) != "1" || Number(sy) != "1")
        {
            parts.Add(Number(sx) == Number(sy) ? $"scale({Number(sx)})" : $"scale({Number(sx)} {Number(sy)})");
        }

        return parts.Count == 0 ? "translate(0 0)" : string.Join(' ', parts);
    }

    /// <summary>
    ///     Formats a number for an attribute: at most nine decimals, no exponent.
    /// </summary>
    /// <param name="value">The number.</param>
    /// <returns>The text, with a point for the decimal separator.</returns>
    private static string Number(double value)
    {
        var text = Math.Round(value, 9).ToString("0.#########", CultureInfo.InvariantCulture);
        return text == "-0" ? "0" : text;
    }

    /// <summary>
    ///     Escapes text for element content.
    /// </summary>
    /// <param name="value">The text.</param>
    /// <returns>The text with <c>&amp;</c>, <c>&lt;</c>, and <c>&gt;</c> as references.</returns>
    private static string EscapeText(string value)
    {
        return value.Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal).Replace(">", "&gt;", StringComparison.Ordinal);
    }

    /// <summary>
    ///     Escapes text for an attribute value in double quotes.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The value with <c>&amp;</c>, <c>&lt;</c>, the quote, and the white space characters other than a space as references.</returns>
    private static string EscapeAttribute(string value)
    {
        return value
            .Replace("&", "&amp;", StringComparison.Ordinal)
            .Replace("<", "&lt;", StringComparison.Ordinal)
            .Replace("\"", "&quot;", StringComparison.Ordinal)
            .Replace("\t", "&#9;", StringComparison.Ordinal)
            .Replace("\n", "&#10;", StringComparison.Ordinal)
            .Replace("\r", "&#13;", StringComparison.Ordinal);
    }
}
