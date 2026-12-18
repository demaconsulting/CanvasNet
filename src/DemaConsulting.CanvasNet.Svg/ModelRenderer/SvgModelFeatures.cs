using DemaConsulting.CanvasNet.Svg.Model;

namespace DemaConsulting.CanvasNet.Svg.ModelRenderer;

/// <summary>
///     Finds the places where a typed document is rendered by the model renderer as the specifications say and the retired
///     element renderer (kept only to compare against) does something else, so that the parity harness knows which
///     documents it can still compare pixel for pixel.
/// </summary>
/// <remarks>
///     <para>
///         The model renderer is the only renderer of the library. The element renderer stays compiled for this harness
///         alone, and every difference between the two is a place where the model follows SVG 2 and the CSS modules it
///         builds on (and what Chromium and Firefox do) and the element renderer does not. A document with no finding is
///         rendered exactly alike by both; a document with findings is not compared as a whole, only the rest of it, with the
///         elements that own the findings removed (see <c>SvgParityHarness</c>). Each code below is one row of the
///         compliance table in the verification document of the Svg package.
///     </para>
///     <para>The class is stateless and thread-safe.</para>
/// </remarks>
internal static class SvgModelFeatures
{
    /// <summary>
    ///     A <c>pattern</c> inherits its content through an <c>href</c> chain that the model cannot follow the way the
    ///     element renderer does: the chain reaches an element that is not a pattern (the element renderer follows the
    ///     <c>href</c> of any element, SVG 2 only a pattern), or the pattern may have child elements the model dropped.
    /// </summary>
    public const string PatternTemplateChain = "pattern-template-chain";

    /// <summary>
    ///     A property uses <c>inherit</c>, <c>unset</c>, or <c>initial</c>; the element renderer takes <c>inherit</c> and
    ///     <c>unset</c> as the parent's value (the initial 1 for the opacity), but does not interpret <c>initial</c> (CSS
    ///     Cascade 4, 7.3); or a marker reference is <c>inherit</c>, which the element renderer reads as a reference that
    ///     names nothing.
    /// </summary>
    public const string CssWideKeywords = "css-wide-keywords";

    /// <summary>
    ///     The reader dropped an invalid value (CSS Syntax 3: the declaration is ignored, so the next source applies), which
    ///     the element renderer would have kept or rejected; or it accepted a keyword spelled in capitals or with white space
    ///     around it (CSS Values 4: keywords are ASCII case-insensitive), which the element renderer matches exactly and
    ///     drops.
    /// </summary>
    public const string InvalidValues = "invalid-values";

    /// <summary>
    ///     A value that the model reads differently from the element renderer on purpose: a filter whose child elements the
    ///     reader dropped (Filter Effects 1: only the filter primitive elements are primitives; the element renderer counts
    ///     each child), a flood or lighting color that a style sheet or a <c>style</c> attribute sets (the element renderer
    ///     reads the attribute alone), and a fractional <c>font-weight</c> (CSS Fonts 4: 1 to 1000; the element renderer
    ///     drops it).
    /// </summary>
    public const string DifferingSemantics = "differing-semantics";

    /// <summary>
    ///     <c>currentColor</c> or the <c>color</c> property is used (CSS Color 4; SVG 1.1 paint): the element renderer reads
    ///     the keyword as an unrecognized color that paints nothing and ignores <c>color</c>.
    /// </summary>
    public const string CurrentColor = "current-color";

    /// <summary><c>display</c> is specified (CSS Display 3): the element renderer does not know the property.</summary>
    public const string Display = "display";

    /// <summary>
    ///     A marker, pattern, mask, or clip path has ancestors with a style, or (pattern, mask) a style of its own: its content
    ///     inherits from them (SVG 2, Markers and Paint Servers), where the element renderer starts the content from the
    ///     initial values.
    /// </summary>
    public const string ContentInheritance = "content-inheritance";

    /// <summary>
    ///     A <c>clipPath</c> specifies <c>clip-rule</c>: the property is inherited (CSS Masking 1), so its children take it;
    ///     the element renderer reads only a child's own value.
    /// </summary>
    public const string ClipRuleInheritance = "clip-rule-inheritance";

    /// <summary>
    ///     A marker <c>orient</c> is an angle with a unit (SVG 2, 11.6.2: <c>deg</c>, <c>grad</c>, <c>rad</c>, <c>turn</c>),
    ///     which the element renderer reads as 0.
    /// </summary>
    public const string OrientUnits = "orient-units";

    /// <summary>
    ///     A <c>data:</c> <c>href</c> has white space or control characters around or inside it, which the URL Standard
    ///     strips before it is parsed and the element renderer does not.
    /// </summary>
    public const string ImageHrefUrl = "image-href-url";

    /// <summary>
    ///     <c>image-rendering</c> is <c>smooth</c> or <c>high-quality</c> (CSS Images 3), which the element renderer does not
    ///     know and so ignores.
    /// </summary>
    public const string ImageRenderingKeywords = "image-rendering-keywords";

    /// <summary>
    ///     A <c>symbol</c> is in the document: it is never drawn where it is written, only as the instance a <c>use</c> makes
    ///     of it, in a viewport that has the <c>x</c>, <c>y</c>, <c>width</c>, and <c>height</c> of the symbol and the <c>use</c>
    ///     and clips its content unless <c>overflow</c> says otherwise (SVG 2, Structure 5.5); the element renderer draws a
    ///     symbol in place, and clips an instance to nothing.
    /// </summary>
    public const string SymbolInstance = "symbol-instance";

    /// <summary>
    ///     A gradient or a pattern has an <c>href</c> to a template that specifies attributes (coordinates, units, transform,
    ///     spread method, tile, <c>viewBox</c>): they are inherited when the referencing element does not specify them (SVG
    ///     2, Paint Servers 14.1.1), where the element renderer reads them from the referenced element alone.
    /// </summary>
    public const string TemplateAttributes = "template-attributes";

    /// <summary>The features that are differences the model keeps for compliance, never a missing renderer.</summary>
    public static readonly IReadOnlyList<string> ByDesign =
    [
        CssWideKeywords, InvalidValues, PatternTemplateChain, DifferingSemantics, CurrentColor, Display, ContentInheritance,
        ClipRuleInheritance, OrientUnits, ImageHrefUrl, ImageRenderingKeywords, SymbolInstance, TemplateAttributes
    ];

    /// <summary>Lists the differences of a document between the model renderer and the element renderer.</summary>
    /// <param name="document">The document; must not be null.</param>
    /// <returns>The distinct feature codes in alphabetical order; empty when both render the document alike.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="document"/> is null.</exception>
    public static IReadOnlyList<string> FindPending(SvgDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var found = new SortedSet<string>(StringComparer.Ordinal);
        Scan(document, found);
        return [.. found];
    }

    /// <summary>
    ///     Counts the places of a document that contribute a finding: each element whose specified style holds a difference,
    ///     each pattern that cannot follow its template chain, and each load finding that is a dropped invalid value, a
    ///     dropped filter child, or a filter color from a style sheet (one for a flag or a truncated report that has no such
    ///     item).
    /// </summary>
    /// <remarks>
    ///     The count lets a caller localize a finding: removing the element that owns a finding lowers the count, while
    ///     removing an unrelated element does not.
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

        // Walk every node with an explicit stack, so a deep tree cannot overflow the call stack
        var stack = new Stack<SvgNode>();
        stack.Push(document.Root);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            hasFilter |= node is SvgFilter;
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
            item.Code is "svg-filter-color-style");
        if (differing > 0 || (diagnostics.Truncated && hasFilter))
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

        if (node is SvgSymbol)
        {
            found.Add(SymbolInstance);
            count++;
        }

        if (node is SvgGradient or SvgPattern && TemplateSpecifiesAttributes(node, document))
        {
            found.Add(TemplateAttributes);
            count++;
        }

        if (node is SvgMarker { Orient.HasUnit: true })
        {
            found.Add(OrientUnits);
            count++;
        }

        if (node is SvgImage { Href: { Kind: SvgHrefKind.Data } href } && href.Raw != href.Source)
        {
            found.Add(ImageHrefUrl);
            count++;
        }

        if (node is SvgClipPath { Style.ClipRule.IsSpecified: true })
        {
            found.Add(ClipRuleInheritance);
            count++;
        }

        if (node is SvgMarker or SvgClipPath or SvgPattern or SvgMask && InheritsFromStyledAncestors(node, document))
        {
            found.Add(ContentInheritance);
            count++;
        }

        if (node is SvgElement element && !ReferenceEquals(element.Style, SvgStyle.Empty))
        {
            count += InspectStyle(element.Style, found);
        }

        return count;
    }

    /// <summary>
    ///     Tells whether the content of a marker, pattern, mask, or clip path inherits a style: any ancestor has one, or, for
    ///     a pattern or a mask (whose own style the element renderer never applies to its content), the node itself.
    /// </summary>
    /// <param name="node">The marker, pattern, mask, or clip path.</param>
    /// <param name="document">The document.</param>
    /// <returns><see langword="true"/> when a style reaches the content.</returns>
    private static bool InheritsFromStyledAncestors(SvgNode node, SvgDocument document)
    {
        for (var current = node is SvgPattern or SvgMask ? node : document.ParentOf(node); current is not null; current = document.ParentOf(current))
        {
            if (current is SvgElement element && !ReferenceEquals(element.Style, SvgStyle.Empty))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Inspects the specified style of an element.</summary>
    /// <param name="style">The style.</param>
    /// <param name="found">The findings so far.</param>
    /// <returns>The number of findings the style contributes.</returns>
    private static int InspectStyle(SvgStyle style, SortedSet<string> found)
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
            Wide(style.TextAnchor) || Wide(style.ClipRule) ||
            style.MarkerStart.Kind == SvgValueKind.Inherit || style.MarkerMid.Kind == SvgValueKind.Inherit ||
            style.MarkerEnd.Kind == SvgValueKind.Inherit)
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

        if (style.Color.IsSpecified || IsCurrent(style.Fill) || IsCurrent(style.Stroke) ||
            style.StopColor.Kind == SvgValueKind.CurrentColor || style.FloodColor.Kind == SvgValueKind.CurrentColor ||
            style.LightingColor.Kind == SvgValueKind.CurrentColor)
        {
            found.Add(CurrentColor);
            count++;
        }

        if (style.Display.IsSpecified)
        {
            found.Add(Display);
            count++;
        }

        if (style.ImageRendering is { Kind: SvgValueKind.Value, Value: SvgImageRendering.Smooth or SvgImageRendering.HighQuality })
        {
            found.Add(ImageRenderingKeywords);
            count++;
        }

        return count;
    }

    /// <summary>Tells whether a specified paint is <c>currentColor</c>, or a paint server reference with that fallback.</summary>
    /// <param name="paint">The specified paint.</param>
    /// <returns><see langword="true"/> for <c>currentColor</c>.</returns>
    private static bool IsCurrent(SvgValue<SvgPaint> paint) =>
        paint.Kind == SvgValueKind.Value &&
        (paint.Value is SvgPaintCurrentColor || paint.Value is SvgPaintReference { Fallback: SvgPaintCurrentColor });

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

    /// <summary>Tells whether a gradient or a pattern has a template along its <c>href</c> chain that specifies an attribute.</summary>
    /// <param name="node">The gradient or pattern.</param>
    /// <param name="document">The document.</param>
    /// <returns><see langword="true"/> when an attribute could be inherited.</returns>
    private static bool TemplateSpecifiesAttributes(SvgNode node, SvgDocument document)
    {
        var visited = new HashSet<SvgNode>(ReferenceEqualityComparer.Instance) { node };
        var current = node;
        while (TemplateOf(current, document) is { } next && visited.Add(next))
        {
            if (SpecifiesAttribute(next))
            {
                return true;
            }

            current = next;
        }

        return false;
    }

    /// <summary>Gets the template of a gradient or a pattern.</summary>
    /// <param name="node">The gradient or pattern.</param>
    /// <param name="document">The document.</param>
    /// <returns>The template, or <see langword="null"/>.</returns>
    private static SvgNode? TemplateOf(SvgNode node, SvgDocument document) => node switch
    {
        SvgGradient { Template: { } template } => document.Resolve(template),
        SvgPattern { Template: { } template } => document.Resolve(template),
        _ => null,
    };

    /// <summary>Tells whether a gradient or a pattern specifies an attribute a referencing element could inherit.</summary>
    /// <param name="node">The gradient or pattern.</param>
    /// <returns><see langword="true"/> when one is specified.</returns>
    private static bool SpecifiesAttribute(SvgNode node) => node switch
    {
        SvgLinearGradient g => g.Units is not null || g.GradientTransform is not null || g.Spread is not null ||
            g.X1 is not null || g.Y1 is not null || g.X2 is not null || g.Y2 is not null,
        SvgRadialGradient g => g.Units is not null || g.GradientTransform is not null || g.Spread is not null ||
            g.Cx is not null || g.Cy is not null || g.R is not null || g.Fx is not null || g.Fy is not null || g.Fr is not null,
        SvgPattern p => p.X is not null || p.Y is not null || p.Width is not null || p.Height is not null ||
            p.Units is not null || p.ContentUnits is not null || p.PatternTransform is not null || p.ViewBox is not null ||
            p.AspectRatio is not null,
        _ => false,
    };

    /// <summary>Tells whether a value is a CSS-wide keyword.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="value">The specified value.</param>
    /// <returns><see langword="true"/> for <c>inherit</c> or <c>initial</c>.</returns>
    private static bool Wide<T>(SvgValue<T> value) => value.Kind is SvgValueKind.Inherit or SvgValueKind.Initial;
}
