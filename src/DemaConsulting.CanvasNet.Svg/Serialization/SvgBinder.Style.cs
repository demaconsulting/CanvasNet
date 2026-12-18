using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Svg.Model;
using DemaConsulting.CanvasNet.Svg.ModelRenderer;

namespace DemaConsulting.CanvasNet.Svg.Serialization;

/// <summary>The cascade half of <see cref="SvgBinder"/>: resolves an element's specified style.</summary>
internal sealed partial class SvgBinder
{
    /// <summary>The presentation properties the model carries, which is also the set of attributes read as such.</summary>
    private static readonly HashSet<string> PresentationProperties = new(StringComparer.Ordinal)
    {
        "fill", "fill-opacity", "fill-rule", "stroke", "stroke-opacity", "clip-rule", "image-rendering",
        "stroke-width", "stroke-linecap", "stroke-linejoin", "stroke-miterlimit", "stroke-dasharray",
        "stroke-dashoffset", "font-family", "font-size", "font-weight", "font-style",
        "letter-spacing", "word-spacing", "text-anchor", "baseline-shift", "dominant-baseline",
        "alignment-baseline", "text-decoration", "writing-mode", "direction", "white-space", "opacity",
        "clip-path", "mask", "filter", "marker-start", "marker-mid", "marker-end", "overflow", "stop-color",
        "stop-opacity", "flood-color", "flood-opacity", "lighting-color", "color", "display", "visibility", "paint-order",
    };

    /// <summary>
    ///     The properties whose value is a keyword the model matches without regard to case or white space, where the element
    ///     renderer matches the text exactly.
    /// </summary>
    private static readonly HashSet<string> KeywordProperties = new(StringComparer.Ordinal)
    {
        "fill-rule", "clip-rule", "image-rendering", "stroke-linecap", "stroke-linejoin", "font-style", "text-anchor", "overflow",
    };

    /// <summary>The <c>font-size</c> keywords kept symbolically for the renderer to resolve.</summary>
    private static readonly string[] FontSizeKeywords =
    [
        "xx-small", "x-small", "small", "medium", "large", "x-large", "xx-large", "xxx-large", "larger", "smaller",
    ];

    /// <summary>The <c>baseline-shift</c> keywords kept symbolically.</summary>
    private static readonly string[] BaselineShiftKeywords = ["baseline", "sub", "super"];

    /// <summary>The filter primitives that take a flood or lighting color.</summary>
    private static readonly HashSet<string> FilterColorElements = new(StringComparer.Ordinal)
    {
        "feFlood", "feDropShadow", "feDiffuseLighting", "feSpecularLighting",
    };

    /// <summary>The declarations of the element being resolved, reused to avoid an allocation per element.</summary>
    private readonly List<(string Name, string Value)> _declarations = [];

    /// <summary>A parser for one property value.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="text">The trimmed text.</param>
    /// <param name="value">The parsed value.</param>
    /// <returns><see langword="true"/> when the text is valid.</returns>
    private delegate bool TryParser<T>(string text, out T value);

    /// <summary>The outcome of applying one property.</summary>
    private enum ApplyResult
    {
        /// <summary>The name is not a property the model carries.</summary>
        Unknown,

        /// <summary>The value was applied.</summary>
        Applied,

        /// <summary>The value is invalid and was dropped.</summary>
        Invalid,
    }

    /// <summary>Resolves the cascade of an element: attribute, then style sheet, then inline <c>style</c>.</summary>
    /// <param name="index">The element.</param>
    /// <returns>The interned style; <see cref="SvgStyle.Empty"/> when nothing applies.</returns>
    private SvgStyle ComputeStyle(int index)
    {
        // Gather the declarations in ascending precedence; a later valid one overrides an earlier one
        _declarations.Clear();

        // The font shorthand attribute ranks below every other source of the font longhands it expands to
        if (Attr(index, "font") is { } fontShorthand && ExpandFont(fontShorthand) is { } fontLonghands)
        {
            _declarations.AddRange(fontLonghands);
        }

        foreach (var attribute in _raw.GetAttributes(index).Where(a => PresentationProperties.Contains(a.Name)))
        {
            _declarations.Add((attribute.Name, attribute.Value));

            // The former element renderer reads an attribute exactly as written, so white space around a keyword spoils it
            if (KeywordProperties.Contains(attribute.Name) && attribute.Value.Length != attribute.Value.Trim().Length)
            {
                _invalidSeen = true;
            }
        }

        var attributeCount = _declarations.Count;

        if (!_css.IsEmpty)
        {
            _css.AppendMatches(_raw, index, _declarations);
        }

        if (Attr(index, "style") is { } inline)
        {
            _declarations.AddRange(SvgCssCascade.ParseDeclarations(inline));
        }

        // The former element renderer reads the colors of a flood, a drop shadow, and a light from the attribute alone, so a
        // style sheet or inline value for them is a difference of meaning that a consumer comparing the two must know
        if (FilterColorElements.Contains(_raw[index].Name) &&
            _declarations.Skip(attributeCount).Any(d => d.Name is "flood-color" or "flood-opacity" or "lighting-color"))
        {
            Diagnose("svg-filter-color-style", $"A style sheet or style attribute sets a filter color of <{_raw[index].Name}>.", index);
        }

        ExpandFontShorthandDeclarations(_declarations);

        if (_declarations.Count == 0)
        {
            return SvgStyle.Empty;
        }

        // Apply them to a fresh style, then share the canonical instance. The declarations before attributeCount are
        // presentation attributes, the rest are CSS (style sheet rules and the style attribute)
        var style = new SvgStyle();
        for (var i = 0; i < _declarations.Count; i++)
        {
            var (name, value) = _declarations[i];
            if (ApplyProperty(style, name, value, fromAttribute: i < attributeCount) == ApplyResult.Invalid)
            {
                Invalid(index, name, value);
            }
            else if (KeywordProperties.Contains(name) && value.Any(char.IsUpper) && value is not ("optimizeSpeed" or "optimizeQuality"))
            {
                // The keyword matches without regard to case here, but the former element renderer matches it exactly (the two
                // image-rendering keywords written with a capital are spelled so)
                _invalidSeen = true;
            }
        }

        return _styles.Intern(style);
    }

    /// <summary>
    ///     Replaces each <c>font</c> shorthand declaration by the longhands it stands for, in place, so the cascade's
    ///     last-declaration-wins rule applies to them as to any other declaration; an invalid shorthand is dropped.
    /// </summary>
    /// <param name="declarations">The declarations in ascending precedence.</param>
    private static void ExpandFontShorthandDeclarations(List<(string Name, string Value)> declarations)
    {
        if (!declarations.Exists(d => d.Name == "font"))
        {
            return;
        }

        var expanded = new List<(string Name, string Value)>(declarations.Count + 5);
        foreach (var declaration in declarations)
        {
            if (declaration.Name != "font")
            {
                expanded.Add(declaration);
            }
            else if (ExpandFont(declaration.Value) is { } longhands)
            {
                expanded.AddRange(longhands.Select(l => (l.Property, l.Value)));
            }
        }

        declarations.Clear();
        declarations.AddRange(expanded);
    }
    /// <summary>Applies one declaration to a style that has not been interned yet.</summary>
    /// <param name="s">The style being filled in.</param>
    /// <param name="name">The property name, lower case.</param>
    /// <param name="text">The value text.</param>
    /// <param name="fromAttribute">
    ///     Whether the declaration is a presentation attribute rather than CSS (a style sheet rule or the <c>style</c>
    ///     attribute): SVG 2 (Types, "Attribute syntax") lets a presentation attribute take a <c>&lt;number&gt;</c> where
    ///     the CSS grammar allows a length only.
    /// </param>
    /// <returns>Whether the property is known and its value valid.</returns>
    private static ApplyResult ApplyProperty(SvgStyle s, string name, string text, bool fromAttribute)
    {
        var v = text.Trim();
        switch (name)
        {
            case "fill":
                if (Parse<SvgPaint>(v, true, SvgValueParser.TryParsePaint) is { } fill) { s.Fill = fill; break; }
                return ApplyResult.Invalid;
            case "fill-opacity":
                if (Parse<float>(v, true, SvgValueParser.TryParseOpacity) is { } fo) { s.FillOpacity = fo; break; }
                return ApplyResult.Invalid;
            case "fill-rule":
                if (ParseKeyword(v, true, SvgKeywords.FillRule) is { } fr) { s.FillRule = fr; break; }
                return ApplyResult.Invalid;
            case "stroke":
                if (Parse<SvgPaint>(v, true, SvgValueParser.TryParsePaint) is { } stroke) { s.Stroke = stroke; break; }
                return ApplyResult.Invalid;
            case "stroke-opacity":
                if (Parse<float>(v, true, SvgValueParser.TryParseOpacity) is { } so) { s.StrokeOpacity = so; break; }
                return ApplyResult.Invalid;
            case "clip-rule":
                if (ParseKeyword(v, true, SvgKeywords.FillRule) is { } cr) { s.ClipRule = cr; break; }
                return ApplyResult.Invalid;
            case "image-rendering":
                if (ParseKeyword(v, true, SvgKeywords.ImageRendering) is { } ir) { s.ImageRendering = ir; break; }
                return ApplyResult.Invalid;
            case "stroke-width":
                if (Parse<SvgLength>(v, true, SvgValueParser.TryParseLength) is { } sw) { s.StrokeWidth = sw; break; }
                return ApplyResult.Invalid;
            case "stroke-linecap":
                if (ParseKeyword(v, true, SvgKeywords.LineCap) is { } lc) { s.StrokeLineCap = lc; break; }
                return ApplyResult.Invalid;
            case "stroke-linejoin":
                if (ParseKeyword(v, true, SvgKeywords.LineJoin) is { } lj) { s.StrokeLineJoin = lj; break; }
                return ApplyResult.Invalid;
            case "stroke-miterlimit":
                if (Parse<float>(v, true, TryParseMiterLimit) is { } ml) { s.StrokeMiterLimit = ml; break; }
                return ApplyResult.Invalid;
            case "stroke-dasharray":
                if (Parse<EquatableArray<SvgLength>>(v, true, TryParseDashArray) is { } da) { s.StrokeDashArray = da; break; }
                return ApplyResult.Invalid;
            case "stroke-dashoffset":
                if (Parse<SvgLength>(v, true, SvgValueParser.TryParseLength) is { } dof) { s.StrokeDashOffset = dof; break; }
                return ApplyResult.Invalid;
            case "font-family":
                if (Parse<EquatableArray<string>>(v, true, TryParseFamilies) is { } ff) { s.FontFamily = ff; break; }
                return ApplyResult.Invalid;
            case "font-size":
                if (Parse<SvgLength>(v, true, fromAttribute ? TryParseFontSize : TryParseCssFontSize) is { } fs) { s.FontSize = fs; break; }
                return ApplyResult.Invalid;
            case "font-weight":
                if (Parse<SvgFontWeight>(v, true, SvgValueParser.TryParseFontWeight) is { } fw) { s.FontWeight = fw; break; }
                return ApplyResult.Invalid;
            case "font-style":
                if (Parse<SvgFontSlant>(v, true, TryParseFontStyle) is { } fst) { s.FontStyle = fst; break; }
                return ApplyResult.Invalid;
            case "line-height":
                if (ParseNormalOr(v, true, SvgValueParser.TryParseLength) is { } lh) { s.LineHeight = lh; break; }
                return ApplyResult.Invalid;
            case "letter-spacing":
                if (ParseNormalOr(v, true, SvgValueParser.TryParseLength) is { } ls) { s.LetterSpacing = ls; break; }
                return ApplyResult.Invalid;
            case "word-spacing":
                if (ParseNormalOr(v, true, SvgValueParser.TryParseLength) is { } ws) { s.WordSpacing = ws; break; }
                return ApplyResult.Invalid;
            case "text-anchor":
                if (ParseKeyword(v, true, SvgKeywords.TextAnchor) is { } ta) { s.TextAnchor = ta; break; }
                return ApplyResult.Invalid;
            case "baseline-shift":
                if (Parse<SvgLength>(v, false, TryParseBaselineShift) is { } bs) { s.BaselineShift = bs; break; }
                return ApplyResult.Invalid;
            case "dominant-baseline":
                if (Parse<string>(v, false, SvgValueParser.TryParseKeywords) is { } db) { s.DominantBaseline = db; break; }
                return ApplyResult.Invalid;
            case "alignment-baseline":
                if (Parse<string>(v, false, SvgValueParser.TryParseKeywords) is { } ab) { s.AlignmentBaseline = ab; break; }
                return ApplyResult.Invalid;
            case "text-decoration":
                if (Parse<string>(v, false, SvgValueParser.TryParseKeywords) is { } td) { s.TextDecoration = td; break; }
                return ApplyResult.Invalid;
            case "writing-mode":
                if (Parse<string>(v, true, SvgValueParser.TryParseKeywords) is { } wm) { s.WritingMode = wm; break; }
                return ApplyResult.Invalid;
            case "direction":
                if (Parse<string>(v, true, SvgValueParser.TryParseKeywords) is { } dir) { s.Direction = dir; break; }
                return ApplyResult.Invalid;
            case "white-space":
                if (Parse<string>(v, true, SvgValueParser.TryParseKeywords) is { } wsp) { s.WhiteSpace = wsp; break; }
                return ApplyResult.Invalid;
            case "opacity":
                if (Parse<float>(v, false, SvgValueParser.TryParseOpacity) is { } op) { s.Opacity = op; break; }
                return ApplyResult.Invalid;
            case "clip-path":
                if (ParseReference<SvgClipPath>(v) is { } cp) { s.ClipPath = cp; break; }
                return ApplyResult.Invalid;
            case "mask":
                if (ParseReference<SvgMask>(v) is { } mk) { s.Mask = mk; break; }
                return ApplyResult.Invalid;
            case "filter":
                if (ParseReference<SvgFilter>(v) is { } fl) { s.Filter = fl; break; }
                return ApplyResult.Invalid;
            case "marker-start":
                if (ParseReference<SvgMarker>(v) is { } ms) { s.MarkerStart = ms; break; }
                return ApplyResult.Invalid;
            case "marker-mid":
                if (ParseReference<SvgMarker>(v) is { } mm) { s.MarkerMid = mm; break; }
                return ApplyResult.Invalid;
            case "marker-end":
                if (ParseReference<SvgMarker>(v) is { } me) { s.MarkerEnd = me; break; }
                return ApplyResult.Invalid;
            case "overflow":
                // The user-agent style sheet gives overflow: hidden to a marker, a pattern, a symbol, an image, and a nested
                // svg, so a revert takes the element's user-agent value, which the renderer finds for an unspecified one
                if (IsRevert(v)) { s.Overflow = default; break; }
                if (ParseKeyword(v, false, SvgKeywords.Overflow) is { } ov) { s.Overflow = ov; break; }
                return ApplyResult.Invalid;
            case "stop-color":
                if (ParseColor(v, false, isColorProperty: false) is { } sc) { s.StopColor = sc; break; }
                return ApplyResult.Invalid;
            case "stop-opacity":
                if (Parse<float>(v, false, SvgValueParser.TryParseOpacity) is { } sto) { s.StopOpacity = sto; break; }
                return ApplyResult.Invalid;
            case "flood-color":
                if (ParseColor(v, false, isColorProperty: false) is { } fc) { s.FloodColor = fc; break; }
                return ApplyResult.Invalid;
            case "flood-opacity":
                if (Parse<float>(v, false, SvgValueParser.TryParseOpacity) is { } flo) { s.FloodOpacity = flo; break; }
                return ApplyResult.Invalid;
            case "lighting-color":
                if (ParseColor(v, false, isColorProperty: false) is { } light) { s.LightingColor = light; break; }
                return ApplyResult.Invalid;
            case "color":
                if (ParseColor(v, true, isColorProperty: true) is { } color) { s.Color = color; break; }
                return ApplyResult.Invalid;
            case "display":
                if (Parse<SvgDisplay>(v, false, TryParseDisplay) is { } display) { s.Display = display; break; }
                return ApplyResult.Invalid;
            case "visibility":
                if (ParseKeyword(v, true, SvgKeywords.Visibility) is { } vis) { s.Visibility = vis; break; }
                return ApplyResult.Invalid;
            case "paint-order":
                if (Parse<SvgPaintOrder>(v, true, TryParsePaintOrder) is { } po) { s.PaintOrder = po; break; }
                return ApplyResult.Invalid;
            default:
                return ApplyResult.Unknown;
        }

        return ApplyResult.Applied;
    }

    /// <summary>
    ///     Parses a <c>paint-order</c> value: <c>normal</c>, or one to three of <c>fill</c>, <c>stroke</c>, and <c>markers</c>,
    ///     each at most once (SVG 2, Painting); the keywords that are left out follow in that default order.
    /// </summary>
    /// <param name="text">The trimmed value.</param>
    /// <param name="value">The order when the text is valid.</param>
    /// <returns><see langword="true"/> when the text is valid.</returns>
    private static bool TryParsePaintOrder(string text, out SvgPaintOrder value)
    {
        value = SvgPaintOrder.Normal;
        var tokens = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 1 && tokens[0].Equals("normal", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (tokens.Length is 0 or > 3)
        {
            return false;
        }

        // Fill is 0, stroke 1, markers 2; the listed ones come first and the rest follow in that order
        var order = new List<int>(3);
        foreach (var token in tokens)
        {
            var part = token.ToLowerInvariant() switch { "fill" => 0, "stroke" => 1, "markers" => 2, _ => -1 };
            if (part < 0 || order.Contains(part))
            {
                return false;
            }

            order.Add(part);
        }

        for (var part = 0; part < 3; part++)
        {
            if (!order.Contains(part))
            {
                order.Add(part);
            }
        }

        value = (order[0], order[1]) switch
        {
            (0, 1) => SvgPaintOrder.Normal,
            (0, _) => SvgPaintOrder.FillMarkersStroke,
            (1, 0) => SvgPaintOrder.StrokeFillMarkers,
            (1, _) => SvgPaintOrder.StrokeMarkersFill,
            (_, 0) => SvgPaintOrder.MarkersFillStroke,
            _ => SvgPaintOrder.MarkersStrokeFill,
        };
        return true;
    }

    /// <summary>Recognizes the CSS-wide keywords.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="text">The trimmed value.</param>
    /// <param name="inherited"><see langword="true"/> when the property is inherited, so <c>unset</c> means <c>inherit</c>.</param>
    /// <param name="value">The keyword as a value.</param>
    /// <returns><see langword="true"/> when the text is <c>inherit</c>, <c>initial</c>, <c>unset</c>, <c>revert</c>, or <c>revert-layer</c>.</returns>
    /// <remarks>
    ///     <c>revert</c> rolls the cascade back to the origin below the author's, which is the user-agent style sheet
    ///     (CSS Cascade 4, 7.3.2): the author origin includes the presentation attributes and every style sheet, so a
    ///     lower declaration of the same element is discarded as well. The user-agent style sheet of SVG sets none of the
    ///     properties the model carries except <c>overflow</c> and <c>display</c> (which <see cref="ApplyProperty"/>
    ///     handles), so for the rest <c>revert</c> computes as <c>unset</c>. With no cascade layers in a style sheet,
    ///     <c>revert-layer</c> rolls back to the same place (CSS Cascade 5, 6.4.2: the layer below the author's one is the
    ///     user-agent origin).
    /// </remarks>
    private static bool TryWide<T>(string text, bool inherited, out SvgValue<T> value)
    {
        value = default;
        if (text.Equals("inherit", StringComparison.OrdinalIgnoreCase))
        {
            value = SvgValue<T>.Inherit;
        }
        else if (text.Equals("initial", StringComparison.OrdinalIgnoreCase))
        {
            value = SvgValue<T>.Initial;
        }
        else if (IsUnsetOrRevert(text))
        {
            value = inherited ? SvgValue<T>.Inherit : SvgValue<T>.Initial;
        }
        else
        {
            return false;
        }

        return true;
    }

    /// <summary>Tells whether a value is <c>unset</c>, <c>revert</c>, or <c>revert-layer</c>, which all compute as <c>unset</c> here.</summary>
    /// <param name="text">The trimmed value.</param>
    /// <returns><see langword="true"/> for one of the three keywords.</returns>
    private static bool IsUnsetOrRevert(string text) =>
        text.Equals("unset", StringComparison.OrdinalIgnoreCase) ||
        IsRevert(text);

    /// <summary>Tells whether a value is <c>revert</c> or <c>revert-layer</c>.</summary>
    /// <param name="text">The trimmed value.</param>
    /// <returns><see langword="true"/> for one of the two keywords.</returns>
    private static bool IsRevert(string text) =>
        text.Equals("revert", StringComparison.OrdinalIgnoreCase) ||
        text.Equals("revert-layer", StringComparison.OrdinalIgnoreCase);

    /// <summary>Expands a <c>font</c> shorthand, where <c>revert</c> reverts every longhand it stands for.</summary>
    /// <param name="value">The shorthand value.</param>
    /// <returns>The longhands, or <see langword="null"/> when the shorthand is invalid.</returns>
    private static IReadOnlyList<(string Property, string Value)>? ExpandFont(string value)
    {
        var text = value.Trim();
        return IsRevert(text)
            ? [("font-style", text), ("font-weight", text), ("font-size", text), ("line-height", text), ("font-family", text)]
            : SvgRenderSupport.ExpandFontShorthand(value);
    }

    /// <summary>Parses a value with a parser, or a CSS-wide keyword.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="text">The trimmed value.</param>
    /// <param name="inherited">Whether the property is inherited.</param>
    /// <param name="parser">The value parser.</param>
    /// <returns>The specified value, or <see langword="null"/> when invalid.</returns>
    private static SvgValue<T>? Parse<T>(string text, bool inherited, TryParser<T> parser)
    {
        if (TryWide<T>(text, inherited, out var wide))
        {
            return wide;
        }

        return parser(text, out var value) ? SvgValue<T>.Of(value) : null;
    }

    /// <summary>Parses a color-valued property: a color, <c>currentColor</c>, or a CSS-wide keyword.</summary>
    /// <param name="text">The trimmed value.</param>
    /// <param name="inherited">Whether the property is inherited.</param>
    /// <param name="isColorProperty">
    ///     <see langword="true"/> for the <c>color</c> property itself, where <c>currentColor</c> is <c>inherit</c> (CSS Color 4).
    /// </param>
    /// <returns>The specified value, or <see langword="null"/> when invalid.</returns>
    private static SvgValue<Rgba32>? ParseColor(string text, bool inherited, bool isColorProperty)
    {
        if (TryWide<Rgba32>(text, inherited, out var wide))
        {
            return wide;
        }

        if (text.Equals("currentcolor", StringComparison.OrdinalIgnoreCase))
        {
            return isColorProperty ? SvgValue<Rgba32>.Inherit : SvgValue<Rgba32>.CurrentColor;
        }

        return SvgValueParser.TryParseColor(text, out var color) ? SvgValue<Rgba32>.Of(color) : null;
    }

    /// <summary>The <c>&lt;display-outside&gt;</c> keywords of CSS Display 3.</summary>
    private static readonly HashSet<string> DisplayOutside = new(StringComparer.OrdinalIgnoreCase) { "block", "inline", "run-in" };

    /// <summary>The <c>&lt;display-inside&gt;</c> keywords of CSS Display 3.</summary>
    private static readonly HashSet<string> DisplayInside = new(StringComparer.OrdinalIgnoreCase)
    {
        "flow", "flow-root", "table", "flex", "grid", "ruby",
    };

    /// <summary>The single keywords of CSS Display 3 other than <c>none</c> and <c>contents</c>: <c>&lt;display-internal&gt;</c> and <c>&lt;display-legacy&gt;</c>, and the ones that stand alone.</summary>
    private static readonly HashSet<string> DisplayStandalone = new(StringComparer.OrdinalIgnoreCase)
    {
        "table-row-group", "table-header-group", "table-footer-group", "table-row", "table-cell", "table-column-group",
        "table-column", "table-caption", "ruby-base", "ruby-text", "ruby-base-container", "ruby-text-container",
        "inline-block", "inline-table", "inline-flex", "inline-grid", "list-item",
    };

    /// <summary>
    ///     Parses a <c>display</c> value by the grammar of CSS Display 3 (the one and the two-value syntax, and the
    ///     <c>list-item</c> forms) down to what an SVG element does with it.
    /// </summary>
    /// <param name="text">The value.</param>
    /// <param name="value">
    ///     <see cref="SvgDisplay.None"/> for <c>none</c>, <see cref="SvgDisplay.Contents"/> for <c>contents</c>, otherwise
    ///     <see cref="SvgDisplay.Inline"/>: any other valid value leaves an SVG element rendered.
    /// </param>
    /// <returns><see langword="true"/> for a valid <c>display</c> value.</returns>
    /// <remarks>
    ///     <c>[ &lt;display-outside&gt; || &lt;display-inside&gt; ] | &lt;display-listitem&gt; | &lt;display-internal&gt; |
    ///     &lt;display-box&gt; | &lt;display-legacy&gt;</c>, where <c>&lt;display-listitem&gt;</c> is
    ///     <c>&lt;display-outside&gt;? &amp;&amp; [ flow | flow-root ]? &amp;&amp; list-item</c>. Keywords match without regard to
    ///     case; a value the grammar does not allow (<c>block block</c>, <c>table flex</c>, <c>none block</c>, an unknown
    ///     keyword) is invalid and dropped, so a lower declaration applies.
    /// </remarks>
    private static bool TryParseDisplay(string text, out SvgDisplay value)
    {
        value = SvgDisplay.Inline;
        var tokens = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        switch (tokens.Length)
        {
            case 1:
                if (tokens[0].Equals("none", StringComparison.OrdinalIgnoreCase))
                {
                    value = SvgDisplay.None;
                    return true;
                }

                if (tokens[0].Equals("contents", StringComparison.OrdinalIgnoreCase))
                {
                    value = SvgDisplay.Contents;
                    return true;
                }

                return DisplayOutside.Contains(tokens[0]) || DisplayInside.Contains(tokens[0]) || DisplayStandalone.Contains(tokens[0]);

            case 2 or 3:
                return tokens.Any(token => token.Equals("list-item", StringComparison.OrdinalIgnoreCase))
                    ? IsListItemDisplay(tokens)
                    : tokens.Length == 2 && IsOutsideAndInside(tokens[0], tokens[1]);

            default:
                return false;
        }
    }

    /// <summary>Tells whether two keywords are one <c>&lt;display-outside&gt;</c> and one <c>&lt;display-inside&gt;</c>, in either order.</summary>
    /// <param name="first">The first keyword.</param>
    /// <param name="second">The second keyword.</param>
    /// <returns><see langword="true"/> for a valid pair.</returns>
    private static bool IsOutsideAndInside(string first, string second) =>
        (DisplayOutside.Contains(first) && DisplayInside.Contains(second)) ||
        (DisplayOutside.Contains(second) && DisplayInside.Contains(first));

    /// <summary>
    ///     Tells whether the keywords are a <c>&lt;display-listitem&gt;</c>: <c>list-item</c> once, with at most one
    ///     <c>&lt;display-outside&gt;</c> and at most one of <c>flow</c> and <c>flow-root</c>.
    /// </summary>
    /// <param name="tokens">The two or three keywords, one of which is <c>list-item</c>.</param>
    /// <returns><see langword="true"/> for a valid list item value.</returns>
    private static bool IsListItemDisplay(string[] tokens)
    {
        int items = 0, outsides = 0, flows = 0;
        foreach (var token in tokens)
        {
            if (token.Equals("list-item", StringComparison.OrdinalIgnoreCase))
            {
                items++;
            }
            else if (DisplayOutside.Contains(token))
            {
                outsides++;
            }
            else if (token.Equals("flow", StringComparison.OrdinalIgnoreCase) || token.Equals("flow-root", StringComparison.OrdinalIgnoreCase))
            {
                flows++;
            }
            else
            {
                return false;
            }
        }

        return items == 1 && outsides <= 1 && flows <= 1;
    }

    /// <summary>Parses a keyword property, or a CSS-wide keyword.</summary>
    /// <typeparam name="T">The enumeration.</typeparam>
    /// <param name="text">The trimmed value.</param>
    /// <param name="inherited">Whether the property is inherited.</param>
    /// <param name="table">The keyword table.</param>
    /// <returns>The specified value, or <see langword="null"/> when invalid.</returns>
    private static SvgValue<T>? ParseKeyword<T>(string text, bool inherited, SvgKeywords.Table<T> table)
        where T : unmanaged, Enum
    {
        if (TryWide<T>(text, inherited, out var wide))
        {
            return wide;
        }

        return table.TryParse(text, out var value) ? SvgValue<T>.Of(value) : null;
    }

    /// <summary>Parses a property whose <c>normal</c> keyword is its initial value.</summary>
    /// <param name="text">The trimmed value.</param>
    /// <param name="inherited">Whether the property is inherited.</param>
    /// <param name="parser">The length parser.</param>
    /// <returns>The specified value, or <see langword="null"/> when invalid.</returns>
    private static SvgValue<SvgLength>? ParseNormalOr(string text, bool inherited, TryParser<SvgLength> parser) =>
        text.Equals("normal", StringComparison.OrdinalIgnoreCase)
            ? SvgValue<SvgLength>.Initial
            : Parse(text, inherited, parser);

    /// <summary>Parses a <c>url(#id)</c> or <c>none</c> property, where <c>none</c> is the initial value.</summary>
    /// <typeparam name="T">The kind of element referenced.</typeparam>
    /// <param name="text">The trimmed value.</param>
    /// <returns>The specified value, or <see langword="null"/> when invalid.</returns>
    private static SvgValue<SvgRef<T>>? ParseReference<T>(string text)
        where T : SvgNode
    {
        if (TryWide<SvgRef<T>>(text, false, out var wide))
        {
            return wide;
        }

        if (!SvgValueParser.TryParseReference<T>(text, out var reference))
        {
            return null;
        }

        return reference is { } r ? SvgValue<SvgRef<T>>.Of(r) : SvgValue<SvgRef<T>>.Initial;
    }

    /// <summary>Parses <c>stroke-miterlimit</c>, which must be at least 1.</summary>
    /// <param name="text">The value.</param>
    /// <param name="value">The limit.</param>
    /// <returns><see langword="true"/> for a number of 1 or more.</returns>
    private static bool TryParseMiterLimit(string text, out float value) =>
        SvgValueParser.TryParseNumber(text, out value) && value >= 1;

    /// <summary>Parses <c>stroke-dasharray</c>: <c>none</c> or a non-empty list of non-negative lengths.</summary>
    /// <param name="text">The value.</param>
    /// <param name="value">The list; empty for <c>none</c>.</param>
    /// <returns><see langword="true"/> for a valid value.</returns>
    private static bool TryParseDashArray(string text, out EquatableArray<SvgLength> value)
    {
        value = default;
        if (text.Equals("none", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (!SvgValueParser.TryParseLengthList(text, out var lengths) || lengths.Length == 0 ||
            lengths.Any(l => l.Expression is null && l.Value < 0))
        {
            return false;
        }

        value = new EquatableArray<SvgLength>(lengths);
        return true;
    }

    /// <summary>Parses a <c>font-family</c> list.</summary>
    /// <param name="text">The value.</param>
    /// <param name="value">The families.</param>
    /// <returns><see langword="true"/> when at least one family is present.</returns>
    private static bool TryParseFamilies(string text, out EquatableArray<string> value)
    {
        var ok = SvgValueParser.TryParseFontFamily(text, out var families);
        value = new EquatableArray<string>(families);
        return ok;
    }

    /// <summary>Parses <c>font-size</c>: a length, a percentage, or a size keyword.</summary>
    /// <param name="text">The value.</param>
    /// <param name="value">The length or symbolic keyword.</param>
    /// <returns><see langword="true"/> for a valid value.</returns>
    private static bool TryParseFontSize(string text, out SvgLength value) =>
        SvgValueParser.TryParseLengthOrKeyword(text, FontSizeKeywords, out value);

    /// <summary>
    ///     Parses a CSS-declared <c>font-size</c>: as <see cref="TryParseFontSize"/>, but a math expression must resolve to a
    ///     length, because the CSS Fonts 4 grammar <c>&lt;length-percentage [0,inf]&gt;</c> has no <c>&lt;number&gt;</c>.
    /// </summary>
    /// <param name="text">The value.</param>
    /// <param name="value">The length or symbolic keyword.</param>
    /// <returns><see langword="true"/> for a valid value.</returns>
    private static bool TryParseCssFontSize(string text, out SvgLength value) =>
        TryParseFontSize(text, out value) &&
        (value.Expression is null || Array.IndexOf(FontSizeKeywords, value.Expression) >= 0 ||
         SvgRenderSupport.ParseFontSizeValue(value.Expression, SvgRenderSupport.RenderState.Initial, numberResultAllowed: false) is not null);

    /// <summary>Parses <c>font-style</c>: <c>normal</c>, <c>italic</c>, or <c>oblique</c> with an optional angle.</summary>
    /// <remarks>The angle (CSS Fonts 4, within -90deg to 90deg, in deg, grad, rad, or turn) is validated and dropped: oblique is drawn as italic.</remarks>
    /// <param name="text">The value.</param>
    /// <param name="value">The slant.</param>
    /// <returns><see langword="true"/> for a valid value.</returns>
    private static bool TryParseFontStyle(string text, out SvgFontSlant value)
    {
        value = default;
        var parts = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        switch (parts.Length)
        {
            case 1:
                return SvgKeywords.FontSlant.TryParse(parts[0], out value);
            case 2 when parts[0].Equals("oblique", StringComparison.OrdinalIgnoreCase) &&
                        SvgRenderSupport.TryParseObliqueAngle(parts[1], out _):
                value = SvgFontSlant.Oblique;
                return true;
            default:
                return false;
        }
    }

    /// <summary>Parses <c>baseline-shift</c>: a length, a percentage, or a keyword.</summary>
    /// <param name="text">The value.</param>
    /// <param name="value">The length or symbolic keyword.</param>
    /// <returns><see langword="true"/> for a valid value.</returns>
    private static bool TryParseBaselineShift(string text, out SvgLength value) =>
        SvgValueParser.TryParseLengthOrKeyword(text, BaselineShiftKeywords, out value);
}
