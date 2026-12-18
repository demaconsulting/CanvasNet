using System.Globalization;
using System.Numerics;
using DemaConsulting.CanvasNet.Svg.Model;

namespace DemaConsulting.CanvasNet.Svg.Serialization;

/// <summary>
///     The second phase of loading: binds the raw arena to typed model nodes, applying the CSS cascade per
///     element. This file holds the entry point, the diagnostics, and the attribute helpers; the element
///     binding, the style properties, and the filter primitives are in the sibling partial files.
/// </summary>
/// <remarks>
///     <para>
///         <b>Error classes.</b> A <i>strict</i> attribute (geometry, <c>d</c>, <c>points</c>,
///         <c>transform</c>, the root <c>viewBox</c>) that is malformed does not fail the load; its message is
///         stored in the node's <see cref="SvgExtras.Fault"/> and the renderer throws it only when it reaches
///         the node, because today's renderer never throws for an unreferenced <c>defs</c> child. A
///         <i>tolerant</i> attribute (root size, paint servers, filters, markers, text lists) is dropped to its
///         default with an <c>svg-invalid-value</c> diagnostic. An <i>ignored</i> property (any CSS property of
///         the cascade) is dropped with the same diagnostic. A limit of <see cref="SvgLimits"/> fails the load.
///     </para>
///     <para>Instances are single use and not thread-safe.</para>
/// </remarks>
internal sealed partial class SvgBinder
{
    /// <summary>The length of the longest attribute value quoted in a message.</summary>
    private const int MaxQuotedLength = 40;

    /// <summary>The raw arena being bound.</summary>
    private readonly SvgRawDocument _raw;

    /// <summary>The cascade of the document's style sheets.</summary>
    private readonly SvgCssCascade _css;

    /// <summary>Interns the styles of this load.</summary>
    private readonly SvgStylePool _styles = new();

    /// <summary>The findings so far.</summary>
    private readonly List<SvgDiagnostic> _diagnostics = [];

    /// <summary>The geometry work charged so far (path commands and points).</summary>
    private long _geometryWork;

    /// <summary><see langword="true"/> once a finding was discarded for lack of room.</summary>
    private bool _truncated;

    /// <summary>
    ///     <see langword="true"/> once a tolerated invalid value was dropped, or a keyword the former element renderer would drop was
    ///     accepted, independent of the findings cap.
    /// </summary>
    private bool _invalidSeen;

    /// <summary>Initializes a binder over a raw document.</summary>
    /// <param name="raw">The raw document.</param>
    /// <param name="css">The cascade of its style sheets.</param>
    private SvgBinder(SvgRawDocument raw, SvgCssCascade css)
    {
        _raw = raw;
        _css = css;
    }

    /// <summary>Binds a raw document to the typed model.</summary>
    /// <param name="raw">The raw document; node 0 is the <c>svg</c> root.</param>
    /// <returns>The typed document with its load findings.</returns>
    /// <exception cref="InvalidDataException">Thrown when a load budget of <see cref="SvgLimits"/> is exceeded.</exception>
    public static SvgDocument Bind(SvgRawDocument raw)
    {
        var cascade = SvgCssCascade.Build(raw.GetStyleSheets(), MediaContextOf(raw));
        var binder = new SvgBinder(raw, cascade);

        // What the style sheets held that the cascade does not apply is reported before the findings of the content
        foreach (var finding in cascade.Findings)
        {
            binder.DiagnoseAt(finding.Code, finding.Message, "style", finding.Line);
        }

        var root = binder.BindRoot();
        var diagnostics = new SvgDiagnostics(
            new EquatableArray<SvgDiagnostic>(binder._diagnostics.ToArray()), binder._truncated, binder._invalidSeen);
        return new SvgDocument(root, diagnostics, raw.DroppedAttributes());
    }

    /// <summary>Gets the rendering context the <c>@media</c> queries of the style sheets are evaluated against: the size of the document.</summary>
    /// <param name="raw">The raw document.</param>
    /// <returns>The size the <c>viewBox</c> gives, else the absolute <c>width</c> and <c>height</c> of the root, else 300 by 150.</returns>
    private static SvgMediaContext MediaContextOf(SvgRawDocument raw)
    {
        if (raw.GetAttribute(0, "viewBox") is { } viewBoxText && SvgValueParser.TryParseViewBox(viewBoxText, out var viewBox))
        {
            return new SvgMediaContext(viewBox.Width, viewBox.Height);
        }

        if (raw.GetAttribute(0, "width") is { } widthText && SvgValueParser.TryParseLength(widthText, out var width)
            && raw.GetAttribute(0, "height") is { } heightText && SvgValueParser.TryParseLength(heightText, out var height)
            && width.Expression is null && height.Expression is null && width.Unit is SvgUnit.None or SvgUnit.Px && height.Unit is SvgUnit.None or SvgUnit.Px
            && width.Value > 0 && height.Value > 0)
        {
            return new SvgMediaContext(width.Value, height.Value);
        }

        return SvgMediaContext.Default;
    }

    /// <summary>Records a finding that is not about the element being bound.</summary>
    /// <param name="code">The stable <c>svg-*</c> code.</param>
    /// <param name="message">The description.</param>
    /// <param name="element">The local name of the element concerned.</param>
    /// <param name="line">The source line.</param>
    private void DiagnoseAt(string code, string message, string element, int line)
    {
        if (_diagnostics.Count >= SvgDiagnostics.MaxItems)
        {
            _truncated = true;
            return;
        }

        _diagnostics.Add(new SvgDiagnostic(code, message, element, line));
    }

    /// <summary>Records a finding about an element.</summary>
    /// <param name="code">The stable <c>svg-*</c> code.</param>
    /// <param name="message">The description.</param>
    /// <param name="index">The arena index of the element concerned.</param>
    private void Diagnose(string code, string message, int index)
    {
        if (_diagnostics.Count >= SvgDiagnostics.MaxItems)
        {
            _truncated = true;
            return;
        }

        var node = _raw[index];
        _diagnostics.Add(new SvgDiagnostic(code, message, node.IsText ? null : node.Name, node.Line));
    }

    /// <summary>Charges geometry work against the document budget.</summary>
    /// <param name="amount">The commands or points just parsed.</param>
    /// <exception cref="InvalidDataException">Thrown when the document total exceeds <see cref="SvgLimits.MaxGeometryWork"/>.</exception>
    private void ChargeGeometry(int amount)
    {
        _geometryWork += amount;
        if (_geometryWork > SvgLimits.MaxGeometryWork)
        {
            ThrowGeometryBudget();
        }
    }

    /// <summary>Fails the load because the document's geometry budget is used up.</summary>
    /// <exception cref="InvalidDataException">Always thrown.</exception>
    private static void ThrowGeometryBudget() =>
        throw new InvalidDataException(
            string.Create(CultureInfo.InvariantCulture, $"The document's path and polygon data exceed {SvgLimits.MaxGeometryWork} commands and points."));

    /// <summary>Shortens an attribute value for a message.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The value, cut with an ellipsis when long.</returns>
    private static string Quote(string value) =>
        value.Length <= MaxQuotedLength ? value : value[..MaxQuotedLength] + "...";

    /// <summary>Reads a raw attribute.</summary>
    /// <param name="index">The element.</param>
    /// <param name="name">The stored attribute name.</param>
    /// <returns>The value, or <see langword="null"/> when absent.</returns>
    private string? Attr(int index, string name) => _raw.ReadAttribute(index, name);

    /// <summary>Records a strict failure on the element being bound, keeping the first.</summary>
    /// <param name="index">The element.</param>
    /// <param name="name">The attribute.</param>
    /// <param name="value">The malformed value.</param>
    /// <param name="fault">The element's first fault so far.</param>
    private void Strict(int index, string name, string value, ref string? fault)
    {
        var message = $"Malformed {name} attribute on <{_raw[index].Name}>: '{Quote(value)}'.";
        fault ??= message;
        Diagnose("svg-deferred-error", message, index);
    }

    /// <summary>Records a tolerated invalid value.</summary>
    /// <param name="index">The element.</param>
    /// <param name="name">The attribute or property.</param>
    /// <param name="value">The invalid value.</param>
    private void Invalid(int index, string name, string value)
    {
        _invalidSeen = true;
        Diagnose("svg-invalid-value", $"Ignored invalid {name} value '{Quote(value)}'.", index);
    }

    /// <summary>Reads a geometry length; a malformed value is a deferred fault.</summary>
    /// <param name="index">The element.</param>
    /// <param name="name">The attribute.</param>
    /// <param name="fault">The element's first fault so far.</param>
    /// <returns>The length, or zero when absent or malformed.</returns>
    private SvgLength LengthStrict(int index, string name, ref string? fault) =>
        LengthStrictOrNull(index, name, ref fault) ?? default;

    /// <summary>Reads an optional geometry length where <c>auto</c> means unspecified.</summary>
    /// <param name="index">The element.</param>
    /// <param name="name">The attribute.</param>
    /// <param name="fault">The element's first fault so far.</param>
    /// <returns>The length, or <see langword="null"/> when absent, <c>auto</c>, or malformed.</returns>
    private SvgLength? LengthStrictOrNull(int index, string name, ref string? fault)
    {
        var text = Attr(index, name);
        if (text is null || text.Trim().Equals("auto", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (SvgValueParser.TryParseLength(text, out var length))
        {
            return length;
        }

        Strict(index, name, text, ref fault);
        return null;
    }

    /// <summary>Reads an optional length, ignoring a malformed one with a diagnostic.</summary>
    /// <param name="index">The element.</param>
    /// <param name="name">The attribute.</param>
    /// <returns>The length, or <see langword="null"/> when absent or malformed.</returns>
    private SvgLength? LengthTolerant(int index, string name)
    {
        var text = Attr(index, name);
        if (text is null)
        {
            return null;
        }

        if (SvgValueParser.TryParseLength(text, out var length))
        {
            return length;
        }

        Invalid(index, name, text);
        return null;
    }

    /// <summary>Reads an optional number, ignoring a malformed one with a diagnostic.</summary>
    /// <param name="index">The element.</param>
    /// <param name="name">The attribute.</param>
    /// <returns>The number, or <see langword="null"/> when absent or malformed.</returns>
    private float? NumberTolerant(int index, string name)
    {
        var text = Attr(index, name);
        if (text is null)
        {
            return null;
        }

        if (SvgValueParser.TryParseNumber(text, out var number))
        {
            return number;
        }

        Invalid(index, name, text);
        return null;
    }

    /// <summary>Reads a number list, ignoring a malformed one with a diagnostic.</summary>
    /// <param name="index">The element.</param>
    /// <param name="name">The attribute.</param>
    /// <returns>The numbers; empty when absent or malformed.</returns>
    private float[] NumberListTolerant(int index, string name)
    {
        var text = Attr(index, name);
        if (text is null)
        {
            return [];
        }

        if (SvgValueParser.TryParseNumberList(text, out var numbers))
        {
            return numbers;
        }

        Invalid(index, name, text);
        return [];
    }

    /// <summary>Reads a length list, ignoring a malformed one with a diagnostic.</summary>
    /// <param name="index">The element.</param>
    /// <param name="name">The attribute.</param>
    /// <returns>The lengths as an array; empty when absent or malformed.</returns>
    private EquatableArray<SvgLength> LengthListTolerant(int index, string name)
    {
        var text = Attr(index, name);
        if (text is null)
        {
            return default;
        }

        if (SvgValueParser.TryParseLengthList(text, out var lengths))
        {
            return new EquatableArray<SvgLength>(lengths);
        }

        Invalid(index, name, text);
        return default;
    }

    /// <summary>Reads an enumeration attribute, ignoring an unknown keyword with a diagnostic.</summary>
    /// <typeparam name="T">The enumeration.</typeparam>
    /// <param name="index">The element.</param>
    /// <param name="name">The attribute.</param>
    /// <param name="table">The keyword table.</param>
    /// <returns>The value, or <see langword="null"/> when absent or unknown.</returns>
    private T? Keyword<T>(int index, string name, SvgKeywords.Table<T> table)
        where T : unmanaged, Enum
    {
        var text = Attr(index, name);
        if (text is null)
        {
            return null;
        }

        if (table.TryParse(text.Trim(), out var value))
        {
            return value;
        }

        Invalid(index, name, text);
        return null;
    }

    /// <summary>Reads a <c>viewBox</c>, ignoring a malformed one with a diagnostic.</summary>
    /// <param name="index">The element.</param>
    /// <returns>The view box, or <see langword="null"/> when absent or malformed.</returns>
    private SvgViewBox? ViewBoxTolerant(int index)
    {
        var text = Attr(index, "viewBox");
        if (text is null)
        {
            return null;
        }

        if (SvgValueParser.TryParseViewBox(text, out var viewBox))
        {
            return viewBox;
        }

        Invalid(index, "viewBox", text);
        return null;
    }

    /// <summary>Reads a <c>preserveAspectRatio</c>, ignoring a malformed one with a diagnostic.</summary>
    /// <param name="index">The element.</param>
    /// <returns>The value, or <see langword="null"/> when absent or malformed.</returns>
    private SvgAspectRatio? AspectRatioTolerant(int index)
    {
        var text = Attr(index, "preserveAspectRatio");
        if (text is null)
        {
            return null;
        }

        if (SvgValueParser.TryParseAspectRatio(text, out var ratio))
        {
            return ratio;
        }

        Invalid(index, "preserveAspectRatio", text);
        return null;
    }

    /// <summary>Reads a transform-valued attribute, ignoring a malformed one with a diagnostic.</summary>
    /// <param name="index">The element.</param>
    /// <param name="name">The attribute (<c>gradientTransform</c> or <c>patternTransform</c>).</param>
    /// <returns>The matrix, or <see langword="null"/> when absent or malformed.</returns>
    private Matrix3x2? TransformTolerant(int index, string name)
    {
        var text = Attr(index, name);
        if (text is null)
        {
            return null;
        }

        if (SvgValueParser.TryParseTransform(text, out var matrix))
        {
            return matrix;
        }

        Invalid(index, name, text);
        return null;
    }

    /// <summary>Reads an <c>href</c>, preferring the SVG 2 spelling over <c>xlink:href</c>.</summary>
    /// <param name="index">The element.</param>
    /// <returns>The trimmed value, or <see langword="null"/> when neither is present.</returns>
    private string? HrefText(int index) => HrefSource(index)?.Trim();

    /// <summary>Reads an <c>href</c> exactly as written, preferring the SVG 2 spelling over <c>xlink:href</c>.</summary>
    /// <param name="index">The element.</param>
    /// <returns>The untrimmed value, or <see langword="null"/> when neither is present.</returns>
    private string? HrefSource(int index) => Attr(index, "href") ?? Attr(index, "xlink:href");

    /// <summary>Reads an <c>href</c> that must name an element of this document.</summary>
    /// <typeparam name="T">The kind of element expected.</typeparam>
    /// <param name="index">The element.</param>
    /// <returns>The reference, or <see langword="null"/> when absent or not a same-document fragment.</returns>
    private SvgRef<T>? FragmentHref<T>(int index)
        where T : SvgNode
    {
        var text = HrefText(index);
        if (text is null)
        {
            return null;
        }

        if (text.Length > 1 && text[0] == '#')
        {
            return new SvgRef<T>(text[1..]);
        }

        Diagnose("svg-unsupported-href", $"Ignored href '{Quote(text)}': only same-document fragments are kept.", index);
        return null;
    }
}
