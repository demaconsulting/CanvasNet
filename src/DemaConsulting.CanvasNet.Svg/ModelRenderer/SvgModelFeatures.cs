using DemaConsulting.CanvasNet.Svg.Model;

namespace DemaConsulting.CanvasNet.Svg.ModelRenderer;

/// <summary>
///     Finds the features of a typed document that <see cref="SvgModelRenderer"/> does not draw yet, so that a caller
///     knows whether a render can match the element renderer pixel for pixel.
/// </summary>
/// <remarks>
///     <para>
///         The port of the element renderer to the model proceeds by feature area. Until it is complete this detector is
///         the gate: a document with no finding is fully ported and must render exactly as <see cref="SvgCodec"/> renders
///         it; a document with findings is "not yet ported" and its model render is not compared. The detector is
///         conservative: it walks every node, referenced or not, and reports a feature wherever it appears.
///     </para>
///     <para>
///         Some findings do not mean a missing renderer but a difference of meaning that the model makes on purpose: the
///         reader drops an invalid property value and lets the next source apply, where the element renderer keeps the
///         first value and ignores the paint it names (<see cref="InvalidValues"/>), and the CSS-wide keyword
///         <c>initial</c> is honored by the model but not by the element renderer, which takes <c>inherit</c> and
///         <c>unset</c> as the model does, so a document with a keyword is still kept apart
///         (<see cref="CssWideKeywords"/>). Each such finding is kept apart so its reason stays visible.
///     </para>
///     <para>The class is stateless and thread-safe.</para>
/// </remarks>
internal static class SvgModelFeatures
{
    /// <summary>A <c>text</c>, <c>tspan</c>, or <c>textPath</c> is present.</summary>
    public const string Text = "text";

    /// <summary>An <c>image</c> is present.</summary>
    public const string Image = "image";

    /// <summary>A nested <c>svg</c> is present.</summary>
    public const string NestedSvg = "nested-svg";

    /// <summary>An unknown element or a <c>foreignObject</c> holds text that the element renderer reports as not drawn.</summary>
    public const string SkippedText = "skipped-text";

    /// <summary>A paint reference names a <c>pattern</c>.</summary>
    public const string Pattern = "pattern";

    /// <summary>A <c>clip-path</c> names a <c>clipPath</c>.</summary>
    public const string ClipPath = "clip-path";

    /// <summary>A <c>mask</c> names a <c>mask</c>.</summary>
    public const string Mask = "mask";

    /// <summary>A <c>filter</c> names a <c>filter</c>.</summary>
    public const string Filter = "filter";

    /// <summary>A <c>marker-start</c>, <c>marker-mid</c>, or <c>marker-end</c> names a <c>marker</c>.</summary>
    public const string Markers = "markers";

    /// <summary>
    ///     A length depends on the font: <c>ex</c> or <c>ch</c> anywhere, or <c>em</c>, <c>rem</c>, <c>lh</c>, or <c>rlh</c>
    ///     in a document that also specifies a font property.
    /// </summary>
    public const string FontRelativeLengths = "font-relative-lengths";

    /// <summary>A property uses <c>inherit</c>, <c>unset</c>, or <c>initial</c>; the element renderer takes <c>inherit</c> and <c>unset</c> as the parent's value (the initial 1 for the opacity), but does not interpret <c>initial</c>.</summary>
    public const string CssWideKeywords = "css-wide-keywords";

    /// <summary>The reader dropped an invalid value, which the element renderer would have kept or rejected.</summary>
    public const string InvalidValues = "invalid-values";

    /// <summary>An element carries a position binding.</summary>
    public const string PositionBindings = "position-bindings";

    /// <summary>The length units whose value depends on the font.</summary>
    private static readonly string[] FontUnits = ["em", "ex", "ch", "rem", "lh", "rlh"];

    /// <summary>Lists the features of a document that the model renderer does not draw yet.</summary>
    /// <param name="document">The document; must not be null.</param>
    /// <returns>The distinct feature codes in alphabetical order; empty when the document is fully ported.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="document"/> is null.</exception>
    public static IReadOnlyList<string> FindPending(SvgDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var found = new SortedSet<string>(StringComparer.Ordinal);
        var scan = new Scan();

        // The flag is independent of the capped findings list, so a truncated report never hides a dropped value
        if (document.Diagnostics.HasInvalidValue || document.Diagnostics.Items.Any(item => item.Code == "svg-invalid-value"))
        {
            found.Add(InvalidValues);
        }

        // Walk every node with an explicit stack, so a deep tree cannot overflow the call stack
        var stack = new Stack<SvgNode>();
        stack.Push(document.Root);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            Inspect(node, document, found, scan);
            foreach (var child in node.GetChildren())
            {
                stack.Push(child);
            }
        }

        // Font properties only matter to a length that is relative to the font
        if (scan.NeedsFontMetrics || (scan.UsesFontRelative && scan.SpecifiesFont))
        {
            found.Add(FontRelativeLengths);
        }

        return [.. found];
    }

    /// <summary>What the walk learned about fonts, which is only decisive once the whole document was seen.</summary>
    private sealed class Scan
    {
        /// <summary>Gets or sets a value indicating whether a length uses <c>ex</c> or <c>ch</c>.</summary>
        public bool NeedsFontMetrics { get; set; }

        /// <summary>Gets or sets a value indicating whether a length uses <c>em</c>, <c>rem</c>, <c>lh</c>, or <c>rlh</c>.</summary>
        public bool UsesFontRelative { get; set; }

        /// <summary>Gets or sets a value indicating whether any style specifies a font property.</summary>
        public bool SpecifiesFont { get; set; }
    }

    /// <summary>Inspects one node.</summary>
    /// <param name="node">The node.</param>
    /// <param name="document">The document, for resolving references.</param>
    /// <param name="found">The findings so far.</param>
    /// <param name="scan">The font facts so far.</param>
    private static void Inspect(SvgNode node, SvgDocument document, SortedSet<string> found, Scan scan)
    {
        switch (node)
        {
            case SvgText or SvgTspan or SvgTextPath:
                found.Add(Text);
                break;
            case SvgImage:
                found.Add(Image);
                break;
            case SvgNestedSvg:
                found.Add(NestedSvg);
                break;
            case SvgOpaqueElement { TextLength: > 0 }:
                found.Add(SkippedText);
                break;
        }

        if (node.Extras?.Binding is not null)
        {
            found.Add(PositionBindings);
        }

        foreach (var length in LengthsOf(node))
        {
            ScanLength(length, scan);
        }

        if (node is SvgElement element && !ReferenceEquals(element.Style, SvgStyle.Empty))
        {
            InspectStyle(element.Style, document, found, scan);
        }
    }

    /// <summary>Inspects the specified style of an element.</summary>
    /// <param name="style">The style.</param>
    /// <param name="document">The document, for resolving references.</param>
    /// <param name="found">The findings so far.</param>
    /// <param name="scan">The font facts so far.</param>
    private static void InspectStyle(SvgStyle style, SvgDocument document, SortedSet<string> found, Scan scan)
    {
        // Effects count only where the reference names an element of the right kind; a dangling one is ignored
        if (Names(style.ClipPath, document))
        {
            found.Add(ClipPath);
        }

        if (Names(style.Mask, document))
        {
            found.Add(Mask);
        }

        if (Names(style.Filter, document))
        {
            found.Add(Filter);
        }

        if (Names(style.MarkerStart, document) || Names(style.MarkerMid, document) || Names(style.MarkerEnd, document))
        {
            found.Add(Markers);
        }

        if (NamesPattern(style.Fill, document) || NamesPattern(style.Stroke, document))
        {
            found.Add(Pattern);
        }

        // The keywords of the properties the renderer reads; none is the initial value of a reference, not a keyword
        if (Wide(style.Fill) || Wide(style.Stroke) || Wide(style.FillOpacity) || Wide(style.StrokeOpacity) ||
            Wide(style.FillRule) || Wide(style.StrokeWidth) || Wide(style.StrokeLineCap) || Wide(style.StrokeLineJoin) ||
            Wide(style.StrokeMiterLimit) || Wide(style.StrokeDashArray) || Wide(style.StrokeDashOffset) ||
            Wide(style.Opacity) || Wide(style.StopColor) || Wide(style.StopOpacity))
        {
            found.Add(CssWideKeywords);
        }

        if (style.FontFamily.IsSpecified || style.FontSize.IsSpecified || style.FontWeight.IsSpecified ||
            style.FontStyle.IsSpecified || style.LineHeight.IsSpecified || style.LetterSpacing.IsSpecified ||
            style.WordSpacing.IsSpecified)
        {
            scan.SpecifiesFont = true;
        }
    }

    /// <summary>Tells whether a reference property names an element of its expected kind.</summary>
    /// <typeparam name="T">The expected kind.</typeparam>
    /// <param name="value">The specified value.</param>
    /// <param name="document">The document.</param>
    /// <returns><see langword="true"/> for a reference that resolves.</returns>
    private static bool Names<T>(SvgValue<SvgRef<T>> value, SvgDocument document)
        where T : SvgNode =>
        value.Kind == SvgValueKind.Value && document.Resolve(value.Value) is not null;

    /// <summary>Tells whether a paint is a reference to a pattern, in its server or its fallback position.</summary>
    /// <param name="value">The specified paint.</param>
    /// <param name="document">The document.</param>
    /// <returns><see langword="true"/> when the paint references a <c>pattern</c>.</returns>
    private static bool NamesPattern(SvgValue<SvgPaint> value, SvgDocument document) =>
        value.Kind == SvgValueKind.Value && value.Value is SvgPaintReference reference &&
        document.Resolve(reference.Server) is SvgPattern;

    /// <summary>Tells whether a value is a CSS-wide keyword.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="value">The specified value.</param>
    /// <returns><see langword="true"/> for <c>inherit</c> or <c>initial</c>.</returns>
    private static bool Wide<T>(SvgValue<T> value) => value.Kind is SvgValueKind.Inherit or SvgValueKind.Initial;

    /// <summary>Enumerates the lengths a node specifies, including the ones in its style.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The lengths, in no particular order.</returns>
    private static IEnumerable<SvgLength> LengthsOf(SvgNode node)
    {
        foreach (var length in GeometryLengths(node))
        {
            yield return length;
        }

        if (node is SvgElement { Style: var style } && !ReferenceEquals(style, SvgStyle.Empty))
        {
            foreach (var length in new[] { style.StrokeWidth, style.StrokeDashOffset, style.FontSize, style.LineHeight, style.LetterSpacing, style.WordSpacing }
                         .Where(v => v.Kind == SvgValueKind.Value).Select(v => v.Value))
            {
                yield return length;
            }

            if (style.StrokeDashArray.Kind == SvgValueKind.Value)
            {
                foreach (var length in style.StrokeDashArray.Value)
                {
                    yield return length;
                }
            }
        }
    }

    /// <summary>Enumerates the geometry lengths of a node's own attributes.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The lengths that are present.</returns>
    private static IEnumerable<SvgLength> GeometryLengths(SvgNode node)
    {
        IEnumerable<SvgLength?> lengths = node switch
        {
            SvgRoot r => [r.Width, r.Height],
            SvgRect r => [r.X, r.Y, r.Width, r.Height, r.Rx, r.Ry],
            SvgCircle c => [c.Cx, c.Cy, c.R],
            SvgEllipse e => [e.Cx, e.Cy, e.Rx, e.Ry],
            SvgLine l => [l.X1, l.Y1, l.X2, l.Y2],
            SvgUse u => [u.X, u.Y, u.Width, u.Height],
            SvgSymbol s => [s.Width, s.Height],
            SvgLinearGradient g => [g.X1, g.Y1, g.X2, g.Y2],
            SvgRadialGradient g => [g.Cx, g.Cy, g.R, g.Fx, g.Fy, g.Fr],
            _ => []
        };

        return lengths.Where(l => l.HasValue).Select(l => l!.Value);
    }

    /// <summary>Records whether a length depends on the font.</summary>
    /// <param name="length">The length.</param>
    /// <param name="scan">The font facts so far.</param>
    private static void ScanLength(SvgLength length, Scan scan)
    {
        if (length.Expression is { } expression)
        {
            ScanExpression(expression, scan);
            return;
        }

        switch (length.Unit)
        {
            case SvgUnit.Ex or SvgUnit.Ch:
                scan.NeedsFontMetrics = true;
                break;
            case SvgUnit.Em or SvgUnit.Rem or SvgUnit.Lh or SvgUnit.Rlh:
                scan.UsesFontRelative = true;
                break;
        }
    }

    /// <summary>Records the font-relative units written inside a math expression.</summary>
    /// <param name="expression">The expression text.</param>
    /// <param name="scan">The font facts so far.</param>
    private static void ScanExpression(string expression, Scan scan)
    {
        // A unit is a run of letters that directly follows a digit or a dot
        var position = 1;
        while (position < expression.Length)
        {
            if (!char.IsAsciiLetter(expression[position]) ||
                !(char.IsAsciiDigit(expression[position - 1]) || expression[position - 1] == '.'))
            {
                position++;
                continue;
            }

            var end = position;
            while (end < expression.Length && char.IsAsciiLetter(expression[end]))
            {
                end++;
            }

            var unit = expression.AsSpan(position, end - position);
            foreach (var fontUnit in FontUnits)
            {
                if (unit.Equals(fontUnit, StringComparison.OrdinalIgnoreCase))
                {
                    scan.UsesFontRelative = true;
                    scan.NeedsFontMetrics |= fontUnit is "ex" or "ch";
                }
            }

            position = end;
        }
    }
}
