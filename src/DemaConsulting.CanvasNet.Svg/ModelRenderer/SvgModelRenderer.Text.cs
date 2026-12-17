using System.Globalization;
using System.Numerics;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Fonts;
using DemaConsulting.CanvasNet.Geometry;
using DemaConsulting.CanvasNet.Svg.Model;
using static DemaConsulting.CanvasNet.Svg.SvgCodec;
using Path = DemaConsulting.CanvasNet.Geometry.Path;

namespace DemaConsulting.CanvasNet.Svg.ModelRenderer;

// The text of the model renderer: the typed counterpart of RenderText, LayoutText, and the unsupported-text reports of
// SvgCodec (issue #184, step 3). The placement of the runs, the anchoring, the spacing, the white-space processing, the
// font choice, and the report collector are the very helpers of the element renderer, taking plain values; this file only
// reads the typed nodes where that renderer reads XML elements. A textPath stays unsupported with the same report (#267).
internal static partial class SvgModelRenderer
{
    /// <summary>One laid-out run of a text: the glyph outlines of consecutive characters that share an element.</summary>
    /// <param name="Path">The run's glyph outlines in the text's local space; never empty.</param>
    /// <param name="State">The cascaded state of the run's element, whose opacity is relative to the <c>text</c>.</param>
    /// <param name="Element">The innermost element (<c>text</c>, <c>tspan</c>, or <c>a</c>) the run's characters belong to.</param>
    private readonly record struct ModelTextRun(Path Path, ModelState State, SvgElement Element);

    /// <summary>One text content element: the <c>text</c> itself or a nested <c>tspan</c> or <c>a</c>.</summary>
    /// <param name="Element">The element.</param>
    /// <param name="State">Its cascaded state.</param>
    /// <param name="BaselineShift">The accumulated <c>baseline-shift</c> of the element and its ancestors, positive up.</param>
    /// <param name="PreserveSpaces"><see langword="true"/> under <c>xml:space="preserve"</c>.</param>
    private sealed record ModelTextSpan(SvgElement Element, ModelState State, float BaselineShift, bool PreserveSpaces);

    /// <summary>A <c>text</c> or <c>tspan</c> and the range of characters its position lists address.</summary>
    /// <param name="position">The element's position lists.</param>
    /// <param name="state">Its cascaded state, the basis of <c>em</c> and <c>%</c> in its lists.</param>
    /// <param name="start">The index of its first character.</param>
    private sealed class ModelPositioned(SvgTextPosition position, ModelState state, int start)
    {
        /// <summary>Gets the position lists.</summary>
        public SvgTextPosition Position { get; } = position;

        /// <summary>Gets the element's cascaded state.</summary>
        public ModelState State { get; } = state;

        /// <summary>Gets the index of the element's first character.</summary>
        public int Start { get; } = start;

        /// <summary>Gets or sets the index after the element's last character.</summary>
        public int End { get; set; } = start;
    }

    /// <summary>The collected content of one <c>text</c>.</summary>
    /// <param name="text">The <c>text</c>.</param>
    /// <param name="collector">The unsupported-feature collector, or <see langword="null"/> when nothing is reported.</param>
    /// <param name="context">The render context.</param>
    private sealed class ModelTextContent(SvgText text, UnsupportedFeatureCollector? collector, Context context)
    {
        /// <summary>Gets the <c>text</c>.</summary>
        public SvgText Text { get; } = text;

        /// <summary>Gets the unsupported-feature collector, or <see langword="null"/>.</summary>
        public UnsupportedFeatureCollector? Collector { get; } = collector;

        /// <summary>Gets the render context.</summary>
        public Context Context { get; } = context;

        /// <summary>Gets the addressable characters in document order.</summary>
        public List<TextCharacter> Characters { get; } = [];

        /// <summary>Gets the text content elements, in document order (the <c>text</c> first).</summary>
        public List<ModelTextSpan> Spans { get; } = [];

        /// <summary>Gets the <c>text</c> and <c>tspan</c> elements with their character ranges.</summary>
        public List<ModelPositioned> Positioned { get; } = [];

        /// <summary>Records a report about the <c>text</c>.</summary>
        /// <param name="code">The report code.</param>
        /// <param name="feature">The feature or reason.</param>
        public void Report(string code, string feature) =>
            Collector?.Add(code, feature, Text, () => DescribeNode(Text));
    }

    /// <summary>Renders a <c>text</c>: lays out its runs and paints them through the effects pipeline of the element.</summary>
    /// <param name="text">The <c>text</c>.</param>
    /// <param name="state">The text's cascaded state.</param>
    /// <param name="transform">The accumulated transform into pixel space.</param>
    /// <param name="context">The render context.</param>
    /// <param name="scope">The recursion depths and the budgets.</param>
    private static void RenderText(SvgText text, ModelState state, Matrix3x2 transform, Context context, Scope scope)
    {
        var characterCount = CountTextCharacters(text);
        if (characterCount == 0)
        {
            return;
        }

        // Charge the characters before the glyph-outline loop begins, so a pathologically long run throws first
        scope.WorkBudget.Charge(characterCount);

        var runs = LayoutText(text, state, context, report: true);

        // Nothing to paint (white space, or a zero font size): the empty outline still goes through the effects pipeline
        if (runs.Count == 0)
        {
            RenderShapeWithEffects(text, Path.Empty, state, transform, context, scope);
            return;
        }

        var combined = CombineTextRuns(runs);
        if (context.Unsupported is { } collector && !IsBoundsWithinCoordinateMagnitude(combined.GetBounds().Transform(transform)))
        {
            collector.Add(SvgUnsupportedFeature.TextNotDrawnCode, "coordinates beyond the supported range", text, () => DescribeNode(text));
        }

        // One run of the text element itself is a plain text
        if (runs.Count == 1 && ReferenceEquals(runs[0].Element, text))
        {
            RenderShapeWithEffects(text, combined, state, transform, context, scope);
            return;
        }

        RenderShapeWithEffects(text, combined, state, transform, context, scope, runs);
    }

    /// <summary>Counts the characters of the character data of a text and everything inside it.</summary>
    /// <param name="node">The <c>text</c>.</param>
    /// <returns>The number of UTF-16 code units, the same count the element renderer charges.</returns>
    private static int CountTextCharacters(SvgNode node)
    {
        var total = 0;
        var stack = new Stack<SvgNode>();
        stack.Push(node);
        while (stack.Count > 0)
        {
            var current = stack.Pop();
            switch (current)
            {
                case SvgTextRun run:
                    total += run.Raw.Length;
                    break;
                case SvgOpaqueElement opaque:
                    total += opaque.TextLength;
                    break;
                default:
                    foreach (var child in current.GetChildren())
                    {
                        stack.Push(child);
                    }

                    break;
            }
        }

        return total;
    }
    /// <summary>Enumerates the character data of a node and its descendants in document order, for quoting in a report.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The runs' characters, and the collapsed sample of each dropped element.</returns>
    private static IEnumerable<string> QuotedPieces(SvgNode node)
    {
        var stack = new Stack<SvgNode>();
        stack.Push(node);
        while (stack.Count > 0)
        {
            var current = stack.Pop();
            switch (current)
            {
                case SvgTextRun run:
                    yield return run.Raw;
                    break;
                case SvgOpaqueElement opaque:
                    yield return opaque.Sample;
                    break;
                default:
                    foreach (var child in current.GetChildren().Reverse())
                    {
                        stack.Push(child);
                    }

                    break;
            }
        }
    }

    /// <summary>Names a node for a report: its name, its <c>id</c>, and the start of its text.</summary>
    /// <param name="node">The node.</param>
    /// <returns>For example <c>&lt;text id="title"&gt; 'Quarterly results'</c>.</returns>
    private static string DescribeNode(SvgNode node) =>
        UnsupportedFeatureCollector.DescribeElement(ElementName(node), node.Id, QuotedPieces(node));

    /// <summary>Gets the local name of the element a node came from.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The name.</returns>
    private static string ElementName(SvgNode node) => node switch
    {
        SvgRoot or SvgNestedSvg => "svg",
        SvgGroup => "g",
        SvgAnchor => "a",
        SvgSwitch => "switch",
        SvgDefs => "defs",
        SvgSymbol => "symbol",
        SvgRect => "rect",
        SvgCircle => "circle",
        SvgEllipse => "ellipse",
        SvgLine => "line",
        SvgPolyline => "polyline",
        SvgPolygon => "polygon",
        SvgPath => "path",
        SvgText => "text",
        SvgTspan { Anchor: true } => "a",
        SvgTspan => "tspan",
        SvgTextPath => "textPath",
        SvgImage => "image",
        SvgUse => "use",
        SvgClipPath => "clipPath",
        SvgMask => "mask",
        SvgMarker => "marker",
        SvgPattern => "pattern",
        SvgLinearGradient => "linearGradient",
        SvgRadialGradient => "radialGradient",
        SvgFilter => "filter",
        SvgOpaqueElement opaque => opaque.Name,
        _ => node.GetType().Name
    };

    /// <summary>Tells whether the character data of a node holds anything but white space.</summary>
    /// <param name="node">The node.</param>
    /// <returns><see langword="true"/> when a character other than white space is inside.</returns>
    private static bool HasVisibleCharacters(SvgNode node) => QuotedPieces(node).Any(piece => !string.IsNullOrWhiteSpace(piece));

    /// <summary>Tells whether a node is, or holds, a <c>text</c> element.</summary>
    /// <param name="node">The node.</param>
    /// <returns><see langword="true"/> when a <c>text</c> is the node or one of its descendants.</returns>
    private static bool HoldsTextElement(SvgNode node)
    {
        var stack = new Stack<SvgNode>();
        stack.Push(node);
        while (stack.Count > 0)
        {
            var current = stack.Pop();
            if (current is SvgText || current is SvgOpaqueElement { HoldsText: true })
            {
                return true;
            }

            foreach (var child in current.GetChildren())
            {
                stack.Push(child);
            }
        }

        return false;
    }

    /// <summary>Reports the text of an element that is skipped as text that is not drawn, once per element.</summary>
    /// <param name="node">The skipped element.</param>
    /// <param name="context">The render context.</param>
    /// <param name="reason">Why it is skipped.</param>
    private static void ReportSkippedText(SvgNode node, Context context, string reason)
    {
        if (context.Unsupported is not { } collector || !collector.TryBeginScan(node))
        {
            return;
        }

        // A foreignObject holds text when it has any character other than white space; any other element when a text
        // element is inside it
        var holdsText = node is SvgOpaqueElement { Name: "foreignObject" } foreign
            ? foreign.Sample.Length > 0
            : node is SvgText || HoldsTextElement(node);
        if (holdsText)
        {
            collector.Add(SvgUnsupportedFeature.TextNotDrawnCode, reason, node, () => DescribeNode(node));
        }
    }

    /// <summary>Lays out a <c>text</c> as styled, positioned runs.</summary>
    /// <param name="text">The <c>text</c>.</param>
    /// <param name="textState">The text's cascaded state.</param>
    /// <param name="context">The render context.</param>
    /// <param name="report"><see langword="true"/> to report unsupported features, as the paint does once.</param>
    /// <returns>The runs; empty when there is nothing to paint.</returns>
    private static List<ModelTextRun> LayoutText(SvgText text, ModelState textState, Context context, bool report)
    {
        var content = new ModelTextContent(text, report ? context.Unsupported : null, context);
        var rootState = textState with { Opacity = 1f };
        var rootShift = ResolveBaselineShift(text, rootState, content);
        CollectTextContent(text, text.Content, new ModelTextSpan(text, rootState, rootShift, IsSpacePreserved(text, context)), content, 0);
        var count = TrimTrailingCollapsibleSpaces(content.Characters);
        foreach (var positioned in content.Positioned)
        {
            positioned.End = Math.Min(positioned.End, count);
        }

        if (content.Characters.Count == 0)
        {
            return [];
        }

        if (content.Collector is not null)
        {
            CollectUnsupportedTextFeatures(content);
        }

        var positions = ResolveCharacterPositions(content);
        return PlaceModelTextRuns(content, positions);
    }

    /// <summary>Places the runs of a collected text with the shared layout and maps them back to their elements.</summary>
    /// <param name="content">The collected content; at least one character.</param>
    /// <param name="positions">The per-character positions.</param>
    /// <returns>The runs that have glyph outlines.</returns>
    private static List<ModelTextRun> PlaceModelTextRuns(ModelTextContent content, CharacterPositions positions)
    {
        var spans = content.Spans.Select(span => new TextSpanLayout(
            span.State.Basis.FontSize,
            span.State.Basis.TextAnchor,
            span.BaselineShift,
            span.State.Basis.LetterSpacing,
            span.State.Basis.WordSpacing)).ToList();
        var placed = PlaceTextRunsCore(
            content.Characters,
            spans,
            positions,
            index => ResolveSpanFont(content.Spans[index].State),
            content.Collector is null ? null : (font, runText) => ReportMissingGlyphs(content, font, runText),
            content.Collector is null ? null : _ => content.Report(SvgUnsupportedFeature.TextNotDrawnCode, "negative font-size"));
        return [.. placed.Select(run => new ModelTextRun(run.Path, content.Spans[run.Span].State, content.Spans[run.Span].Element))];
    }

    /// <summary>Resolves the font of a state.</summary>
    /// <param name="state">The cascaded state.</param>
    /// <returns>The font.</returns>
    private static TrueTypeFont ResolveSpanFont(ModelState state) =>
        state.Fonts.Resolve(state.Basis.FontFamily, state.Basis.FontWeight, state.Basis.FontStyle);

    /// <summary>Reports the characters of a run that no font has a glyph for.</summary>
    /// <param name="content">The collected content, with its collector.</param>
    /// <param name="font">The run's font.</param>
    /// <param name="runText">The run's characters.</param>
    private static void ReportMissingGlyphs(ModelTextContent content, TrueTypeFont font, string runText)
    {
        foreach (var codePoint in GlyphFallback.FindMissing(font, runText))
        {
            content.Report(
                SvgUnsupportedFeature.TextUnsupportedCode,
                $"no font has a glyph for U+{codePoint.ToString("X4", CultureInfo.InvariantCulture)}");
        }
    }

    /// <summary>
    ///     Collects the characters and the content elements of a text: the white-space processing, the nested <c>tspan</c>
    ///     and <c>a</c> elements, and the reports of the content that is not drawn.
    /// </summary>
    /// <param name="element">The <c>text</c>, <c>tspan</c>, or <c>a</c> whose content is collected.</param>
    /// <param name="nodes">The element's content.</param>
    /// <param name="span">The element's own span.</param>
    /// <param name="content">The collected content.</param>
    /// <param name="depth">The nesting depth below the <c>text</c>.</param>
    /// <exception cref="InvalidDataException">Thrown when the elements nest too deeply.</exception>
    private static void CollectTextContent(
        SvgElement element,
        EquatableArray<SvgNode> nodes,
        ModelTextSpan span,
        ModelTextContent content,
        int depth)
    {
        var spanIndex = content.Spans.Count;
        content.Spans.Add(span);
        var positioned = PositionOf(element) is { } position
            ? new ModelPositioned(position, span.State, content.Characters.Count)
            : null;
        if (positioned != null)
        {
            content.Positioned.Add(positioned);
        }

        foreach (var node in nodes)
        {
            switch (node)
            {
                case SvgTextRun run:
                    AppendTextCharacters(content.Characters, run.Raw, spanIndex, span.PreserveSpaces);
                    break;

                case SvgTspan child:
                    {
                        if (depth + 1 >= MaxElementDepth)
                        {
                            throw new InvalidDataException("SVG element nesting exceeds the supported depth.");
                        }

                        var childState = ApplyStyle(span.State, child);
                        var shift = span.BaselineShift + ResolveBaselineShift(child, childState, content);
                        var preserve = child.Space is { } space ? space == SvgXmlSpace.Preserve : span.PreserveSpaces;
                        CollectTextContent(child, child.Content, new ModelTextSpan(child, childState, shift, preserve), content, depth + 1);
                        break;
                    }

                case SvgTextPath textPath:
                    if (content.Collector is not null && HasVisibleCharacters(textPath))
                    {
                        content.Report(SvgUnsupportedFeature.TextNotDrawnCode, "textPath");
                    }

                    break;

                case SvgOpaqueElement opaque:
                    if (content.Collector is not null && opaque.Sample.Length > 0)
                    {
                        content.Report(SvgUnsupportedFeature.TextNotDrawnCode, $"<{opaque.Name}> inside text");
                    }

                    break;
            }
        }

        if (positioned != null)
        {
            positioned.End = content.Characters.Count;
        }
    }

    /// <summary>Gets the position lists of the elements whose lists address characters.</summary>
    /// <param name="element">The <c>text</c>, <c>tspan</c>, or <c>a</c>.</param>
    /// <returns>The position lists; <see langword="null"/> for an <c>a</c>, whose lists are ignored.</returns>
    private static SvgTextPosition? PositionOf(SvgElement element) => element switch
    {
        SvgText text => text.Position,
        SvgTspan { Anchor: false } span => span.Position,
        _ => null
    };

    /// <summary>Gets the position lists of any content element, including an <c>a</c>, for the reports.</summary>
    /// <param name="element">The <c>text</c>, <c>tspan</c>, or <c>a</c>.</param>
    /// <returns>The position lists.</returns>
    private static SvgTextPosition AnyPositionOf(SvgElement element) => element switch
    {
        SvgText text => text.Position,
        SvgTspan span => span.Position,
        _ => SvgTextPosition.Empty
    };

    /// <summary>Tells whether the white space of a text is preserved: the nearest <c>xml:space</c> of the text and its ancestors.</summary>
    /// <param name="text">The <c>text</c>.</param>
    /// <param name="context">The render context, which knows the ancestors.</param>
    /// <returns><see langword="true"/> under <c>xml:space="preserve"</c>.</returns>
    private static bool IsSpacePreserved(SvgText text, Context context)
    {
        if (text.Space is { } own)
        {
            return own == SvgXmlSpace.Preserve;
        }

        foreach (var ancestor in context.AncestorsOf(text))
        {
            if (ancestor.Space is { } space)
            {
                return space == SvgXmlSpace.Preserve;
            }
        }

        return false;
    }

    /// <summary>Resolves the <c>baseline-shift</c> of an element in user units, positive up.</summary>
    /// <param name="element">The <c>text</c>, <c>tspan</c>, or <c>a</c>.</param>
    /// <param name="state">The element's cascaded state.</param>
    /// <param name="content">The collected content, which takes the report of a value it cannot use.</param>
    /// <returns>The shift; zero for <c>baseline</c>, a CSS-wide keyword, and a value that is not usable.</returns>
    private static float ResolveBaselineShift(SvgElement element, ModelState state, ModelTextContent content)
    {
        var specified = element.Style.BaselineShift;
        if (specified.Kind != SvgValueKind.Value)
        {
            return 0f;
        }

        var length = specified.Value;
        if (length.Expression is { } keyword)
        {
            if (keyword.Equals("baseline", StringComparison.OrdinalIgnoreCase))
            {
                return 0f;
            }

            var super = keyword.Equals("super", StringComparison.OrdinalIgnoreCase);
            if (super || keyword.Equals("sub", StringComparison.OrdinalIgnoreCase))
            {
                if (!(state.Basis.FontSize > 0f) || !float.IsFinite(state.Basis.FontSize))
                {
                    return 0f;
                }

                var font = ResolveSpanFont(state);
                var metrics = Rendering.TextRenderer.MeasureText(string.Empty, font, state.Basis.FontSize);
                var half = (metrics.Ascent + metrics.Descent) / 2f;
                return super ? half : -half;
            }
        }

        if (TryResolveSvgLength(length, state.Basis, PercentageAxis.FontSize, out var value, out _))
        {
            return value;
        }

        content.Report(SvgUnsupportedFeature.TextUnsupportedCode, "baseline-shift");
        return 0f;
    }

    /// <summary>Resolves the per-character <c>x</c>, <c>y</c>, <c>dx</c>, and <c>dy</c> positions of a collected text.</summary>
    /// <param name="content">The collected content.</param>
    /// <returns>The positions.</returns>
    /// <exception cref="InvalidDataException">Thrown when an entry of an <c>x</c> or <c>y</c> list is not a valid length.</exception>
    private static CharacterPositions ResolveCharacterPositions(ModelTextContent content)
    {
        var count = content.Characters.Count;
        var positions = new CharacterPositions(new float?[count], new float?[count], new float?[count], new float?[count]);
        foreach (var element in content.Positioned)
        {
            var length = element.End - element.Start;
            if (length <= 0)
            {
                continue;
            }

            ReadPositionList(element, element.Position.X, "x", PercentageAxis.Horizontal, positions.X, length, strict: true);
            ReadPositionList(element, element.Position.Y, "y", PercentageAxis.Vertical, positions.Y, length, strict: true);
            ReadPositionList(element, element.Position.Dx, "dx", PercentageAxis.Horizontal, positions.Dx, length, strict: false);
            ReadPositionList(element, element.Position.Dy, "dy", PercentageAxis.Vertical, positions.Dy, length, strict: false);
        }

        return positions;
    }

    /// <summary>Reads one position list into the per-character values of the range its element addresses.</summary>
    /// <param name="element">The element and its range.</param>
    /// <param name="list">The list.</param>
    /// <param name="name">The attribute name, for messages.</param>
    /// <param name="axis">The viewport axis a percentage resolves against.</param>
    /// <param name="values">The per-character values to fill.</param>
    /// <param name="length">The number of characters the element addresses.</param>
    /// <param name="strict"><see langword="true"/> when an entry that is not a valid length is a fault.</param>
    private static void ReadPositionList(
        ModelPositioned element,
        EquatableArray<SvgLength> list,
        string name,
        PercentageAxis axis,
        float?[] values,
        int length,
        bool strict)
    {
        for (var k = 0; k < length; k++)
        {
            if (k >= list.Count)
            {
                return;
            }

            if (strict)
            {
                values[element.Start + k] = ResolveStrict(list[k], name, element.State.Basis, axis);
            }
            else if (TryResolveSvgLength(list[k], element.State.Basis, axis, out var value, out _))
            {
                values[element.Start + k] = value;
            }
            else
            {
                return;
            }
        }
    }

    /// <summary>Records the text features a text uses that the layout ignores.</summary>
    /// <param name="content">The collected content.</param>
    private static void CollectUnsupportedTextFeatures(ModelTextContent content)
    {
        foreach (var element in content.Spans.Select(span => span.Element))
        {
            var position = AnyPositionOf(element);
            if (position.Rotate.Any(angle => angle != 0f))
            {
                content.Report(SvgUnsupportedFeature.TextUnsupportedCode, "rotate");
            }

            if (position.TextLength is not null)
            {
                content.Report(SvgUnsupportedFeature.TextUnsupportedCode, "textLength");
            }

            if (IsUnsupportedTextValue(KeywordText(element.Style.AlignmentBaseline), "auto", "baseline", "alphabetic"))
            {
                content.Report(SvgUnsupportedFeature.TextUnsupportedCode, "alignment-baseline");
            }

            CollectUnsupportedInheritedTextFeatures(element.Style, content);
        }

        foreach (var ancestor in content.Context.AncestorsOf(content.Text))
        {
            CollectUnsupportedInheritedTextFeatures(ancestor.Style, content);
        }
    }

    /// <summary>Records the unsupported features of the properties that inherit, as one element specifies them.</summary>
    /// <param name="style">The element's specified style.</param>
    /// <param name="content">The collected content.</param>
    private static void CollectUnsupportedInheritedTextFeatures(SvgStyle style, ModelTextContent content)
    {
        var writingMode = style.WritingMode.Kind == SvgValueKind.Value ? style.WritingMode.Value?.Trim() : null;
        if (writingMode != null &&
            (writingMode.StartsWith("tb", StringComparison.OrdinalIgnoreCase) ||
             writingMode.StartsWith("vertical", StringComparison.OrdinalIgnoreCase) ||
             writingMode.StartsWith("sideways", StringComparison.OrdinalIgnoreCase)))
        {
            content.Report(SvgUnsupportedFeature.TextUnsupportedCode, "vertical writing-mode");
        }

        if (style.Direction.Kind == SvgValueKind.Value && string.Equals(style.Direction.Value?.Trim(), "rtl", StringComparison.OrdinalIgnoreCase))
        {
            content.Report(SvgUnsupportedFeature.TextUnsupportedCode, "direction rtl");
        }

        if (IsUnsupportedTextValue(KeywordText(style.DominantBaseline), "auto", "alphabetic"))
        {
            content.Report(SvgUnsupportedFeature.TextUnsupportedCode, "dominant-baseline");
        }

        if (IsUnsupportedTextValue(KeywordText(style.TextDecoration), "none"))
        {
            content.Report(SvgUnsupportedFeature.TextUnsupportedCode, "text-decoration");
        }
    }

    /// <summary>Writes a specified keyword property back as the text the element renderer would read.</summary>
    /// <param name="value">The specified value.</param>
    /// <returns>The keyword, <c>inherit</c>, <c>initial</c>, or <see langword="null"/> when nothing was specified.</returns>
    private static string? KeywordText(SvgValue<string> value) => value.Kind switch
    {
        SvgValueKind.Value => value.Value,
        SvgValueKind.Inherit => "inherit",
        SvgValueKind.Initial => "initial",
        _ => null
    };

    /// <summary>Combines the outlines of every run into one outline, the object bounding box of the text.</summary>
    /// <param name="runs">The runs; at least one.</param>
    /// <returns>The combined outline.</returns>
    private static Path CombineTextRuns(IReadOnlyList<ModelTextRun> runs)
    {
        if (runs.Count == 1)
        {
            return runs[0].Path;
        }

        var builder = new PathBuilder();
        foreach (var run in runs)
        {
            builder.AppendPath(run.Path);
        }

        return builder.Build();
    }

    /// <summary>Computes the painted bounds of the runs: each run's outline expanded by its own stroke.</summary>
    /// <param name="runs">The runs.</param>
    /// <returns>The union of the expanded bounds.</returns>
    private static Rect ComputeTextRunsBounds(IReadOnlyList<ModelTextRun> runs)
    {
        var bounds = Rect.Empty;
        foreach (var run in runs)
        {
            bounds = bounds.Union(ExpandBoundsForStrokeValues(run.Path.GetBounds(), run.State.Stroke is not SvgPaintNone, run.State.StrokeWidth));
        }

        return bounds;
    }

    /// <summary>Computes the object bounding box of the runs: the union of their outlines.</summary>
    /// <param name="runs">The runs.</param>
    /// <returns>The union of the outline bounds.</returns>
    private static Rect ComputeTextRunsGeometryBounds(IReadOnlyList<ModelTextRun> runs)
    {
        var bounds = Rect.Empty;
        foreach (var run in runs)
        {
            bounds = bounds.Union(run.Path.GetBounds());
        }

        return bounds;
    }

    /// <summary>
    ///     Determines whether the runs of a text need one offscreen layer so the opacity of the text applies to them
    ///     together rather than to each run.
    /// </summary>
    /// <param name="runs">The runs of a text, or <see langword="null"/> for a shape or a text of one plain run.</param>
    /// <param name="state">The cascaded state of the text.</param>
    /// <returns><see langword="true"/> for more than one run and an opacity strictly between 0 and 1.</returns>
    private static bool NeedsTextRunsLayer(IReadOnlyList<ModelTextRun>? runs, ModelState state) =>
        runs is { Count: > 1 } && state.Opacity is > 0f and < 1f;

    /// <summary>Paints a shape's outline, or the styled runs of a text.</summary>
    /// <param name="localPath">The shape's outline, or the union of the runs.</param>
    /// <param name="runs">The runs of a text, or <see langword="null"/> to paint <paramref name="localPath"/> with <paramref name="state"/>.</param>
    /// <param name="state">The state to paint with; for runs, its opacity multiplies each run's own.</param>
    /// <param name="transform">The accumulated transform into pixel space.</param>
    /// <param name="context">The render context.</param>
    /// <param name="scope">The recursion depths and the budgets.</param>
    /// <remarks>Every run uses the whole text as the object bounding box of its paint servers.</remarks>
    private static void RenderShapeOrRuns(
        Path localPath,
        IReadOnlyList<ModelTextRun>? runs,
        ModelState state,
        Matrix3x2 transform,
        Context context,
        Scope scope)
    {
        if (runs == null)
        {
            RenderShape(localPath, state, transform, context, scope);
            return;
        }

        foreach (var run in runs)
        {
            var runState = run.State with { Opacity = run.State.Opacity * state.Opacity };
            RenderShape(run.Path, runState, transform, context, scope, boxPath: localPath);
        }
    }
}
