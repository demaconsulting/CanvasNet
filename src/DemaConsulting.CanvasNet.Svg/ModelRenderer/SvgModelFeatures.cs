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
///         (<see cref="CssWideKeywords"/>). A <c>pattern</c> that inherits its content through an <c>href</c> chain the model
///         cannot follow as the element renderer does is kept apart as well (<see cref="PatternTemplateChain"/>). Each such
///         finding is kept apart so its reason stays visible.
///     </para>
///     <para>The class is stateless and thread-safe.</para>
/// </remarks>
internal static class SvgModelFeatures
{
    /// <summary>
    ///     A <c>pattern</c> inherits its content through an <c>href</c> chain that the model cannot follow the way the
    ///     element renderer does: the chain reaches an element that is not a pattern, or the pattern may have child
    ///     elements the model dropped.
    /// </summary>
    public const string PatternTemplateChain = "pattern-template-chain";

    /// <summary>
    ///     A property uses <c>inherit</c>, <c>unset</c>, or <c>initial</c>; the element renderer takes <c>inherit</c> and
    ///     <c>unset</c> as the parent's value (the initial 1 for the opacity), but does not interpret <c>initial</c>; or a
    ///     marker's <c>overflow</c> is <c>inherit</c>, which needs a parent the model does not keep; or a marker reference
    ///     is <c>inherit</c>, which the element renderer reads as a reference that names nothing.
    /// </summary>
    public const string CssWideKeywords = "css-wide-keywords";

    /// <summary>
    ///     The reader dropped an invalid value, which the element renderer would have kept or rejected; or it accepted a
    ///     keyword spelled in capitals or with white space around it, which the element renderer matches exactly and drops.
    /// </summary>
    public const string InvalidValues = "invalid-values";

    /// <summary>
    ///     A value that the model reads differently from the element renderer on purpose: a filter whose child elements the
    ///     reader dropped (the element renderer counts each as a primitive), a flood or lighting color that a style sheet or
    ///     a <c>style</c> attribute sets (the element renderer reads the attribute alone), a <c>line-height</c> attribute (the
    ///     element renderer reads that property from style sheets alone), and a fractional
    ///     <c>font-weight</c> (the element renderer drops it).
    /// </summary>
    public const string DifferingSemantics = "differing-semantics";

    /// <summary>The features that are differences of meaning the model keeps on purpose, never a missing renderer.</summary>
    public static readonly IReadOnlyList<string> ByDesign = [CssWideKeywords, InvalidValues, PatternTemplateChain, DifferingSemantics];

    /// <summary>Lists the features of a document that the model renderer does not draw yet.</summary>
    /// <param name="document">The document; must not be null.</param>
    /// <returns>The distinct feature codes in alphabetical order; empty when the document is fully ported.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="document"/> is null.</exception>
    public static IReadOnlyList<string> FindPending(SvgDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var found = new SortedSet<string>(StringComparer.Ordinal);
        Scan(document, found);
        return [.. found];
    }

    /// <summary>
    ///     Counts the places of a document that contribute a finding: each element whose specified style holds a CSS-wide
    ///     keyword or a fractional font weight, each pattern that cannot follow its template chain, and each load finding
    ///     that is a dropped invalid value, a dropped filter child, a filter color from a style sheet, or a line-height
    ///     attribute (one for a flag or a truncated report that has no such item).
    /// </summary>
    /// <remarks>
    ///     The count lets a caller localize a finding: removing the element that owns a finding lowers the count, while
    ///     removing an unrelated element does not (except for a pattern that is flagged only because the document dropped
    ///     an element somewhere, whose flag goes away with that dropped element).
    /// </remarks>
    /// <param name="document">The document; must not be null.</param>
    /// <returns>The number of contributing places; zero when <see cref="FindPending"/> is empty.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="document"/> is null.</exception>
    public static int CountOccurrences(SvgDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return Scan(document, new SortedSet<string>(StringComparer.Ordinal));
    }

    /// <summary>Walks a document and records its findings.</summary>
    /// <param name="document">The document.</param>
    /// <param name="found">Receives the distinct codes.</param>
    /// <returns>The number of contributing places.</returns>
    private static int Scan(SvgDocument document, SortedSet<string> found)
    {
        var occurrences = 0;

        // The flag is independent of the capped findings list, so a truncated report never hides a dropped value
        var invalidItems = document.Diagnostics.Items.Count(item => item.Code == "svg-invalid-value");
        if (document.Diagnostics.HasInvalidValue || invalidItems > 0)
        {
            found.Add(InvalidValues);
            occurrences += Math.Max(1, invalidItems);
        }

        var hasFilter = false;
        var hasLineHeight = false;

        // Walk every node with an explicit stack, so a deep tree cannot overflow the call stack
        var stack = new Stack<SvgNode>();
        stack.Push(document.Root);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            hasFilter |= node is SvgFilter;
            hasLineHeight |= node is SvgElement { Style.LineHeight.IsSpecified: true };
            occurrences += Inspect(node, document, found);
            foreach (var child in node.GetChildren())
            {
                stack.Push(child);
            }
        }

        // A dropped filter child or a style-sheet filter color changes what the element renderer counts or reads; a
        // truncated report cannot rule either out when the document has a filter
        var diagnostics = document.Diagnostics;
        var differing = diagnostics.Items.Count(item =>
            (item.Code == "svg-unexpected-element" && item.Message.Contains("inside a filter", StringComparison.Ordinal)) ||
            item.Code is "svg-filter-color-style" or "svg-line-height-attribute");
        if (differing > 0 || (diagnostics.Truncated && (hasFilter || hasLineHeight)))
        {
            found.Add(DifferingSemantics);
            occurrences += Math.Max(1, differing);
        }

        return occurrences;
    }

    /// <summary>Inspects one node.</summary>
    /// <param name="node">The node.</param>
    /// <param name="document">The document, for resolving references.</param>
    /// <param name="found">The findings so far.</param>
    /// <returns>The number of findings the node contributes.</returns>
    private static int Inspect(SvgNode node, SvgDocument document, SortedSet<string> found)
    {
        var count = 0;
        if (node is SvgPattern pattern && CannotFollowChain(pattern, document))
        {
            found.Add(PatternTemplateChain);
            count++;
        }

        if (node is SvgElement element && !ReferenceEquals(element.Style, SvgStyle.Empty))
        {
            count += InspectStyle(element.Style, element is SvgMarker, found);
        }

        return count;
    }

    /// <summary>Inspects the specified style of an element.</summary>
    /// <param name="style">The style.</param>
    /// <param name="isMarker">Whether the element is a marker, the only element whose overflow the renderer reads.</param>
    /// <param name="found">The findings so far.</param>
    /// <returns>The number of findings the style contributes.</returns>
    private static int InspectStyle(SvgStyle style, bool isMarker, SortedSet<string> found)
    {
        var count = 0;
        // The keywords of the properties the renderer reads; none is the initial value of a reference, not a keyword. The
        // image-rendering keywords are read by the element renderer as an unknown value that inherits, and a marker
        // reference that inherits is read there as a reference that names nothing. The font properties are not listed:
        // the element renderer interprets the keywords of those, and so does the model renderer
        if (Wide(style.Fill) || Wide(style.Stroke) || Wide(style.FillOpacity) || Wide(style.StrokeOpacity) ||
            Wide(style.FillRule) || Wide(style.StrokeWidth) || Wide(style.StrokeLineCap) || Wide(style.StrokeLineJoin) ||
            Wide(style.StrokeMiterLimit) || Wide(style.StrokeDashArray) || Wide(style.StrokeDashOffset) ||
            Wide(style.Opacity) || Wide(style.StopColor) || Wide(style.StopOpacity) || Wide(style.ImageRendering) ||
            style.MarkerStart.Kind == SvgValueKind.Inherit || style.MarkerMid.Kind == SvgValueKind.Inherit ||
            style.MarkerEnd.Kind == SvgValueKind.Inherit || (isMarker && style.Overflow.Kind == SvgValueKind.Inherit))
        {
            found.Add(CssWideKeywords);
            count++;
        }

        // The element renderer reads a weight as a whole number and keeps the inherited one for anything else
        if (style.FontWeight is { Kind: SvgValueKind.Value, Value: { Kind: SvgFontWeightKind.Number } weight } &&
            !float.IsInteger(weight.Value))
        {
            found.Add(DifferingSemantics);
            count++;
        }

        return count;
    }

    /// <summary>
    ///     Tells whether the content of a pattern is inherited through an <c>href</c> that the model cannot follow the way the
    ///     element renderer does.
    /// </summary>
    /// <param name="pattern">The pattern.</param>
    /// <param name="document">The document.</param>
    /// <returns>
    ///     <see langword="true"/> when the pattern names a template that is not a pattern (the element renderer follows the
    ///     <c>href</c> of any element), or when the pattern has no content of its own and no title or description but had a
    ///     child element the model dropped (the element renderer stops at the first element with any child element, not only
    ///     a drawable one, so it would use this pattern where the model would follow the template or paint nothing).
    /// </returns>
    private static bool CannotFollowChain(SvgPattern pattern, SvgDocument document)
    {
        if (pattern.Template is { } template && document.Find(template.Id) is { } target && target is not SvgPattern)
        {
            return true;
        }

        // A title and a description are kept on the element and count as children; the flag is set per pattern by the reader
        return pattern.Dropped.Any && pattern.Children.Count == 0 && pattern.Extras?.Title is null && pattern.Extras?.Desc is null;
    }

    /// <summary>Tells whether a value is a CSS-wide keyword.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="value">The specified value.</param>
    /// <returns><see langword="true"/> for <c>inherit</c> or <c>initial</c>.</returns>
    private static bool Wide<T>(SvgValue<T> value) => value.Kind is SvgValueKind.Inherit or SvgValueKind.Initial;
}
