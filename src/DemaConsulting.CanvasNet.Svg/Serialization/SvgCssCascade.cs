using System.Globalization;
using System.Text;

namespace DemaConsulting.CanvasNet.Svg.Serialization;

/// <summary>
///     The view of a document's element tree that selector matching needs, so the CSS engine does not depend
///     on how the reader stores the document.
/// </summary>
internal interface ICssElementSource
{
    /// <summary>Gets the local name of an element.</summary>
    /// <param name="element">The element's index.</param>
    /// <returns>The name.</returns>
    string GetName(int element);

    /// <summary>Gets the parent of an element.</summary>
    /// <param name="element">The element's index.</param>
    /// <returns>The parent's index, or a negative number for the root.</returns>
    int GetParent(int element);

    /// <summary>Gets an attribute value of an element.</summary>
    /// <param name="element">The element's index.</param>
    /// <param name="name">The attribute name.</param>
    /// <returns>The value, or <see langword="null"/> when the element has no such attribute.</returns>
    string? GetAttribute(int element, string name);
}

/// <summary>
///     The CSS engine of the SVG reader: parses style sheets and tells, for an element, which declarations
///     apply in cascade order.
/// </summary>
/// <remarks>
///     <para>
///         Supported selectors: type, <c>*</c>, class, id, and compounds of them, lists, and the descendant
///         and child combinators. A selector with an attribute test, a pseudo-class, or a sibling combinator is
///         dropped on its own (the rest of its rule's list still applies); an <c>@media</c> rule is evaluated for the static
///         rendering (see <see cref="SvgCssMedia"/>) and its rules apply when its query matches; any other at-rule
///         (<c>@font-face</c>, <c>@import</c>, <c>@supports</c>, <c>@keyframes</c>, and the like) is skipped and reported
///         in <see cref="Findings"/>; a rule body
///         without its closing brace ends the sheet. <c>!important</c> is stripped and the declaration takes
///         normal precedence. These match the renderer's engine so the cascade resolved at load equals the one
///         resolved at render today.
///     </para>
///     <para>
///         The budgets are those of <see cref="SvgLimits"/>: rules, selectors per rule, segments per selector,
///         declarations per rule, and a cumulative selector-matching work total, which fails the load with an
///         <see cref="InvalidDataException"/> when exceeded. Not thread-safe: the match work counter is per
///         instance.
///     </para>
/// </remarks>
internal sealed class SvgCssCascade
{
    /// <summary>The rules of all style sheets in source order.</summary>
    private readonly List<CssRule> _rules;

    /// <summary>The selector-matching steps charged so far.</summary>
    private long _matchWork;

    /// <summary>Initializes a cascade over <paramref name="rules"/>.</summary>
    /// <param name="rules">The rules in source order.</param>
    /// <param name="findings">What the style sheets held that the cascade does not apply.</param>
    private SvgCssCascade(List<CssRule> rules, IReadOnlyList<SvgCssFinding> findings)
    {
        _rules = rules;
        Findings = findings;
    }

    /// <summary>Gets a value indicating whether no rule exists, so matching can be skipped.</summary>
    public bool IsEmpty => _rules.Count == 0;

    /// <summary>Gets what the style sheets held that the cascade does not apply: at-rules and media queries it cannot evaluate.</summary>
    public IReadOnlyList<SvgCssFinding> Findings { get; }

    /// <summary>Builds the cascade of a document's style sheets.</summary>
    /// <param name="sheets">The text of each style sheet in document order, with the line of its <c>style</c> element.</param>
    /// <param name="media">The rendering context the <c>@media</c> rules are evaluated against.</param>
    /// <returns>The cascade; empty when no sheet holds a usable rule.</returns>
    /// <exception cref="InvalidDataException">Thrown when the style sheets hold more than <see cref="SvgLimits.MaxCssRules"/> rules.</exception>
    public static SvgCssCascade Build(IEnumerable<(string Text, int Line)> sheets, SvgMediaContext media)
    {
        var rules = new List<CssRule>();
        var parse = new CssParse(media);
        foreach (var (text, line) in sheets)
        {
            parse.Line = line;
            ParseRules(StripComments(text), rules, parse, 0);
        }

        return new SvgCssCascade(rules, parse.Findings());
    }

    /// <summary>Parses a <c>style</c> attribute or a rule body into declarations.</summary>
    /// <param name="text">The declaration text.</param>
    /// <returns>The declarations in source order, at most <see cref="SvgLimits.MaxCssDeclarationsPerRule"/>.</returns>
    public static List<(string Name, string Value)> ParseDeclarations(string text)
    {
        var result = new List<(string, string)>();
        foreach (var part in SplitTopLevel(StripComments(text), ';'))
        {
            var colon = part.IndexOf(':', StringComparison.Ordinal);
            if (colon <= 0)
            {
                continue;
            }

            var name = part[..colon].Trim().ToLowerInvariant();
            var value = StripImportant(part[(colon + 1)..].Trim());
            if (name.Length == 0 || value.Length == 0)
            {
                continue;
            }

            result.Add((name, value));
            if (result.Count >= SvgLimits.MaxCssDeclarationsPerRule)
            {
                break;
            }
        }

        return result;
    }

    /// <summary>Appends the declarations of every rule that matches an element, in ascending precedence.</summary>
    /// <param name="document">The raw document the element belongs to.</param>
    /// <param name="element">The element's arena index.</param>
    /// <param name="output">The list the declarations are appended to; later entries win.</param>
    /// <exception cref="InvalidDataException">Thrown when the cumulative matching work exceeds <see cref="SvgLimits.MaxCssMatchWork"/>.</exception>
    public void AppendMatches(ICssElementSource document, int element, List<(string Name, string Value)> output)
    {
        // Find each matching rule with the highest specificity among its matching selectors
        List<(int Ids, int Classes, int Types, int Order)>? hits = null;
        for (var r = 0; r < _rules.Count; r++)
        {
            var best = (Ids: -1, Classes: -1, Types: -1);
            foreach (var specificity in _rules[r].Selectors.Where(s => Matches(document, element, s)).Select(s => s.Specificity))
            {
                best = IsHigher(specificity, best) ? specificity : best;
            }

            if (best.Ids >= 0)
            {
                (hits ??= []).Add((best.Ids, best.Classes, best.Types, r));
            }
        }

        // Order by specificity, then by source order, so a later declaration of equal weight wins
        if (hits is null)
        {
            return;
        }

        hits.Sort((a, b) =>
        {
            var c = a.Ids.CompareTo(b.Ids);
            c = c != 0 ? c : a.Classes.CompareTo(b.Classes);
            c = c != 0 ? c : a.Types.CompareTo(b.Types);
            return c != 0 ? c : a.Order.CompareTo(b.Order);
        });
        foreach (var hit in hits)
        {
            output.AddRange(_rules[hit.Order].Declarations);
        }
    }

    /// <summary>Tells whether a <c>style</c> element's <c>type</c> names CSS, so its text is a style sheet.</summary>
    /// <param name="type">The attribute value, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> for an absent, empty, or <c>text/css</c> type.</returns>
    public static bool IsStyleSheetType(string? type) =>
        string.IsNullOrWhiteSpace(type) || type.Trim().Equals("text/css", StringComparison.OrdinalIgnoreCase);

    /// <summary>Compares two specificities.</summary>
    /// <param name="a">The candidate.</param>
    /// <param name="b">The current best.</param>
    /// <returns><see langword="true"/> when <paramref name="a"/> is more specific than <paramref name="b"/>.</returns>
    private static bool IsHigher((int Ids, int Classes, int Types) a, (int Ids, int Classes, int Types) b)
    {
        if (a.Ids != b.Ids)
        {
            return a.Ids > b.Ids;
        }

        return a.Classes != b.Classes ? a.Classes > b.Classes : a.Types > b.Types;
    }

    /// <summary>Tells whether a selector matches an element.</summary>
    /// <param name="document">The raw document.</param>
    /// <param name="element">The element.</param>
    /// <param name="selector">The selector.</param>
    /// <returns><see langword="true"/> when the whole chain matches.</returns>
    private bool Matches(ICssElementSource document, int element, CssSelector selector) =>
        MatchChain(document, element, selector, selector.Compounds.Length - 1);

    /// <summary>Matches the compound at <paramref name="segment"/> against an element, then the rest of the chain.</summary>
    /// <param name="document">The raw document.</param>
    /// <param name="element">The element the segment must match.</param>
    /// <param name="selector">The selector.</param>
    /// <param name="segment">The segment index, counting down to 0.</param>
    /// <returns><see langword="true"/> when segments 0 to <paramref name="segment"/> match from here upward.</returns>
    private bool MatchChain(ICssElementSource document, int element, CssSelector selector, int segment)
    {
        // Charge one step, failing the load deterministically when a hostile sheet needs too many
        if (++_matchWork > SvgLimits.MaxCssMatchWork)
        {
            throw new InvalidDataException(
                string.Create(CultureInfo.InvariantCulture, $"The document's style sheets need more than {SvgLimits.MaxCssMatchWork} selector-matching steps."));
        }

        if (!MatchesCompound(document, element, selector.Compounds[segment]))
        {
            return false;
        }

        if (segment == 0)
        {
            return true;
        }

        // Child: the parent only; descendant: any ancestor
        var parent = document.GetParent(element);
        if (selector.Combinators[segment] == CssCombinator.Child)
        {
            return parent >= 0 && MatchChain(document, parent, selector, segment - 1);
        }

        for (var ancestor = parent; ancestor >= 0; ancestor = document.GetParent(ancestor))
        {
            if (MatchChain(document, ancestor, selector, segment - 1))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Tells whether a compound selector matches an element.</summary>
    /// <param name="document">The raw document.</param>
    /// <param name="element">The element.</param>
    /// <param name="compound">The compound.</param>
    /// <returns><see langword="true"/> when type, id, and every class match.</returns>
    private static bool MatchesCompound(ICssElementSource document, int element, CssCompound compound)
    {
        if (compound.Type is not null && compound.Type != document.GetName(element))
        {
            return false;
        }

        if (compound.Id is not null && document.GetAttribute(element, "id")?.Trim() != compound.Id)
        {
            return false;
        }

        if (compound.Classes.Length == 0)
        {
            return true;
        }

        var classes = document.GetAttribute(element, "class")?.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries) ?? [];
        return compound.Classes.All(required => Array.IndexOf(classes, required) >= 0);
    }

    /// <summary>Parses the rules of a style sheet, or of the block of a <c>@media</c> rule, into <paramref name="rules"/>.</summary>
    /// <param name="text">The text, without comments.</param>
    /// <param name="rules">Receives the rules that have at least one supported selector and one declaration.</param>
    /// <param name="parse">The context of the parse: the media, the line, and the findings.</param>
    /// <param name="depth">How many <c>@media</c> blocks the text is nested in.</param>
    /// <exception cref="InvalidDataException">Thrown when the rules exceed <see cref="SvgLimits.MaxCssRules"/>.</exception>
    private static void ParseRules(string text, List<CssRule> rules, CssParse parse, int depth)
    {
        var i = 0;
        while (i < text.Length)
        {
            // Skip white space, then at-rules as one unit
            while (i < text.Length && char.IsWhiteSpace(text[i]))
            {
                i++;
            }

            if (i >= text.Length)
            {
                return;
            }

            if (text[i] == '@')
            {
                i = ReadAtRule(text, i, rules, parse, depth);
                continue;
            }

            // A rule is "selectors { declarations }", its body ending at the brace that balances the first one
            var open = text.IndexOf('{', i);
            if (open < 0)
            {
                return;
            }

            var close = FindMatchingBrace(text, open);
            if (close < 0)
            {
                // An unterminated body is dropped, but the rules after it still apply: scanning resumes at the
                // selector token that sits directly before the next opening brace, as the former element renderer does
                var nested = text.IndexOf('{', open + 1);
                if (nested < 0)
                {
                    return;
                }

                i = FindSelectorRecoveryStart(text, nested);
                continue;
            }

            var selectors = ParseSelectorList(text[i..open]);
            var declarations = ParseDeclarations(text[(open + 1)..close]);
            i = close + 1;
            if (selectors.Count > 0 && declarations.Count > 0)
            {
                rules.Add(new CssRule([.. selectors], [.. declarations], rules.Count));
                if (rules.Count > SvgLimits.MaxCssRules)
                {
                    throw new InvalidDataException(
                        string.Create(CultureInfo.InvariantCulture, $"The document's style sheets contain more than {SvgLimits.MaxCssRules} rules."));
                }
            }
        }
    }

    /// <summary>
    ///     Reads an at-rule: a <c>@media</c> block whose query matches is parsed as rules, a <c>@charset</c> and a
    ///     <c>@namespace</c> are skipped, and anything else is skipped and reported.
    /// </summary>
    /// <param name="text">The sheet.</param>
    /// <param name="start">The index of the <c>@</c>.</param>
    /// <param name="rules">Receives the rules of a matching <c>@media</c> block.</param>
    /// <param name="parse">The context of the parse.</param>
    /// <param name="depth">How many <c>@media</c> blocks the text is nested in.</param>
    /// <returns>The index after the at-rule.</returns>
    private static int ReadAtRule(string text, int start, List<CssRule> rules, CssParse parse, int depth)
    {
        var nameEnd = ReadName(text, start + 1);
        var name = text[(start + 1)..nameEnd].ToLowerInvariant();

        // The prelude ends at the first semicolon or brace outside strings and parentheses
        var end = FindAtRuleEnd(text, nameEnd);
        if (end >= text.Length || text[end] == ';')
        {
            if (name is not ("charset" or "namespace"))
            {
                parse.Report(name);
            }

            return Math.Min(text.Length, end + 1);
        }

        var close = FindMatchingBrace(text, end);
        var next = close < 0 ? text.Length : close + 1;
        if (name != "media" || depth >= MaxMediaDepth)
        {
            parse.Report(name);
            return next;
        }

        var prelude = text[nameEnd..end];
        if (SvgCssMedia.Matches(prelude, parse.Media, out var problem) && close >= 0)
        {
            ParseRules(text[(end + 1)..close], rules, parse, depth + 1);
        }

        if (problem is not null)
        {
            parse.ReportQuery(problem);
        }

        return next;
    }

    /// <summary>Finds where the prelude of an at-rule ends.</summary>
    /// <param name="text">The sheet.</param>
    /// <param name="from">The index after the name of the at-rule.</param>
    /// <returns>The index of the <c>;</c> or <c>{</c>, or the length of the text.</returns>
    private static int FindAtRuleEnd(string text, int from)
    {
        var quote = '\0';
        var parentheses = 0;
        var i = from;
        while (i < text.Length)
        {
            var c = text[i];
            if (quote != '\0')
            {
                // Inside a string: a backslash escapes the next character
                i += c == '\\' ? 2 : 1;
                if (c == quote)
                {
                    quote = '\0';
                }

                continue;
            }

            if (parentheses == 0 && c is ';' or '{')
            {
                return i;
            }

            if (c is '"' or '\'')
            {
                quote = c;
            }
            else if (c == '(')
            {
                parentheses++;
            }
            else if (c == ')')
            {
                parentheses = Math.Max(0, parentheses - 1);
            }

            i++;
        }
        return text.Length;
    }
    /// <summary>Finds the brace that closes the block opened at <paramref name="open"/>.</summary>
    /// <param name="text">The sheet.</param>
    /// <param name="open">The index of the opening brace.</param>
    /// <returns>The index of the balancing <c>}</c>, or -1 when the block is never closed.</returns>
    private static int FindMatchingBrace(string text, int open)
    {
        var depth = 0;
        for (var i = open; i < text.Length; i++)
        {
            depth += BraceDelta(text[i]);
            if (depth == 0)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>
    ///     Finds where the selector of the next rule starts after an unterminated rule: the single compound-selector
    ///     token (type, class, id, or universal characters, no white space inside) that precedes the brace.
    /// </summary>
    /// <param name="text">The sheet.</param>
    /// <param name="brace">The index of the next rule's opening brace.</param>
    /// <returns>The start of the recovered selector; <paramref name="brace"/> itself when no token precedes it.</returns>
    private static int FindSelectorRecoveryStart(string text, int brace)
    {
        var position = brace;
        while (position > 0 && char.IsWhiteSpace(text[position - 1]))
        {
            position--;
        }

        while (position > 0 && (IsNameChar(text[position - 1]) || text[position - 1] is '.' or '#' or '*'))
        {
            position--;
        }

        return position;
    }

    /// <summary>Gets how a character changes the brace nesting depth.</summary>
    /// <param name="c">The character.</param>
    /// <returns>1 for <c>{</c>, -1 for <c>}</c>, otherwise 0.</returns>
    private static int BraceDelta(char c)
    {
        if (c == '{')
        {
            return 1;
        }

        return c == '}' ? -1 : 0;
    }

    /// <summary>Parses a comma-separated selector list, dropping unsupported members.</summary>
    /// <param name="text">The text before a rule's <c>{</c>.</param>
    /// <returns>The supported selectors, at most <see cref="SvgLimits.MaxCssSelectorsPerRule"/>.</returns>
    private static List<CssSelector> ParseSelectorList(string text)
    {
        var result = new List<CssSelector>();
        foreach (var part in text.Split(','))
        {
            if (result.Count >= SvgLimits.MaxCssSelectorsPerRule)
            {
                break;
            }

            if (TryParseSelector(part.Trim(), out var selector))
            {
                result.Add(selector);
            }
        }

        return result;
    }

    /// <summary>Parses one complex selector.</summary>
    /// <param name="text">The trimmed selector text.</param>
    /// <param name="selector">The parsed selector.</param>
    /// <returns><see langword="false"/> for an empty, unsupported, or too long selector.</returns>
    private static bool TryParseSelector(string text, out CssSelector selector)
    {
        selector = null!;
        if (text.Length == 0 || text.IndexOfAny([':', '[', ']', '+', '~']) >= 0)
        {
            return false;
        }

        // Split on white space (descendant) and '>' (child) into compounds
        var compounds = new List<CssCompound>();
        var combinators = new List<CssCombinator>();
        var current = new StringBuilder();
        var pending = CssCombinator.None;
        foreach (var c in text + " ")
        {
            if (!char.IsWhiteSpace(c) && c != '>')
            {
                current.Append(c);
                continue;
            }

            if (current.Length > 0)
            {
                if (!TryParseCompound(current.ToString(), out var compound))
                {
                    return false;
                }

                compounds.Add(compound);
                var combinator = pending == CssCombinator.None ? CssCombinator.Descendant : pending;
                combinators.Add(compounds.Count == 1 ? CssCombinator.None : combinator);
                current.Clear();
                pending = CssCombinator.None;
            }

            if (c == '>')
            {
                pending = CssCombinator.Child;
            }
        }

        if (compounds.Count == 0 || compounds.Count > SvgLimits.MaxCssSegmentsPerSelector)
        {
            return false;
        }

        selector = new CssSelector([.. compounds], [.. combinators]);
        return true;
    }

    /// <summary>Parses a compound selector such as <c>rect.a#b</c>.</summary>
    /// <param name="text">The compound text.</param>
    /// <param name="compound">The parsed compound.</param>
    /// <returns><see langword="false"/> when the text is not a type, <c>*</c>, class, and id sequence.</returns>
    private static bool TryParseCompound(string text, out CssCompound compound)
    {
        compound = null!;
        string? type = null;
        string? id = null;
        var classes = new List<string>();
        var i = 0;

        // An optional leading type name or '*'
        if (text[0] == '*')
        {
            i = 1;
        }
        else if (IsNameChar(text[0]))
        {
            i = ReadName(text, 0);
            type = text[..i];
        }

        // Then any number of .class and #id parts
        while (i < text.Length)
        {
            var marker = text[i];
            var end = ReadName(text, i + 1);
            if ((marker != '.' && marker != '#') || end == i + 1)
            {
                return false;
            }

            var name = text[(i + 1)..end];
            if (marker == '.')
            {
                classes.Add(name);
            }
            else
            {
                id = name;
            }

            i = end;
        }

        compound = new CssCompound(type, id, [.. classes]);
        return true;
    }

    /// <summary>Reads a CSS name starting at <paramref name="start"/>.</summary>
    /// <param name="text">The text.</param>
    /// <param name="start">The first index.</param>
    /// <returns>The index after the last name character.</returns>
    private static int ReadName(string text, int start)
    {
        var i = start;
        while (i < text.Length && IsNameChar(text[i]))
        {
            i++;
        }

        return i;
    }

    /// <summary>Tells whether a character may appear in a CSS name.</summary>
    /// <param name="c">The character.</param>
    /// <returns><see langword="true"/> for a letter, digit, <c>_</c>, or <c>-</c>.</returns>
    private static bool IsNameChar(char c) => char.IsLetterOrDigit(c) || c is '_' or '-';

    /// <summary>Removes <c>/* */</c> comments; an unterminated comment drops the rest of the text.</summary>
    /// <param name="css">The text.</param>
    /// <returns>The text without comments.</returns>
    private static string StripComments(string css)
    {
        if (!css.Contains("/*", StringComparison.Ordinal))
        {
            return css;
        }

        var builder = new StringBuilder(css.Length);
        var i = 0;
        while (i < css.Length)
        {
            if (i + 1 < css.Length && css[i] == '/' && css[i + 1] == '*')
            {
                var end = css.IndexOf("*/", i + 2, StringComparison.Ordinal);
                i = end < 0 ? css.Length : end + 2;
                continue;
            }

            builder.Append(css[i++]);
        }

        return builder.ToString();
    }

    /// <summary>Splits on a separator outside parentheses, so <c>url(a;b)</c> stays whole.</summary>
    /// <param name="text">The text.</param>
    /// <param name="separator">The separator.</param>
    /// <returns>The parts.</returns>
    private static List<string> SplitTopLevel(string text, char separator)
    {
        var parts = new List<string>();
        var depth = 0;
        var start = 0;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '(')
            {
                depth++;
            }
            else if (text[i] == ')' && depth > 0)
            {
                depth--;
            }
            else if (text[i] == separator && depth == 0)
            {
                parts.Add(text[start..i]);
                start = i + 1;
            }
        }

        parts.Add(text[start..]);
        return parts;
    }

    /// <summary>Removes a trailing <c>!important</c>.</summary>
    /// <param name="value">The declaration value.</param>
    /// <returns>The value without the flag.</returns>
    private static string StripImportant(string value)
    {
        var bang = value.LastIndexOf('!');
        if (bang >= 0 && value[(bang + 1)..].Trim().Equals("important", StringComparison.OrdinalIgnoreCase))
        {
            return value[..bang].TrimEnd();
        }

        return value;
    }

    /// <summary>How a compound selector relates to the one before it.</summary>
    private enum CssCombinator
    {
        /// <summary>The first compound of a chain.</summary>
        None,

        /// <summary>Any ancestor (white space).</summary>
        Descendant,

        /// <summary>The parent (<c>&gt;</c>).</summary>
        Child,
    }

    /// <summary>A compound selector: an optional type, an optional id, and classes.</summary>
    /// <param name="Type">The type name, or <see langword="null"/> for <c>*</c> or none.</param>
    /// <param name="Id">The id, or <see langword="null"/>.</param>
    /// <param name="Classes">The required classes.</param>
    private sealed record CssCompound(string? Type, string? Id, string[] Classes);

    /// <summary>A complex selector: compounds joined by combinators.</summary>
    private sealed class CssSelector
    {
        /// <summary>Initializes a selector and computes its specificity.</summary>
        /// <param name="compounds">The compounds, leftmost first.</param>
        /// <param name="combinators">The combinator before each compound; the first is <see cref="CssCombinator.None"/>.</param>
        public CssSelector(CssCompound[] compounds, CssCombinator[] combinators)
        {
            Compounds = compounds;
            Combinators = combinators;
            Specificity = (
                compounds.Count(c => c.Id is not null),
                compounds.Sum(c => c.Classes.Length),
                compounds.Count(c => c.Type is not null));
        }

        /// <summary>Gets the compounds, leftmost first.</summary>
        public CssCompound[] Compounds { get; }

        /// <summary>Gets the combinator before each compound.</summary>
        public CssCombinator[] Combinators { get; }

        /// <summary>Gets the specificity as id, class, and type counts.</summary>
        public (int Ids, int Classes, int Types) Specificity { get; }
    }

    /// <summary>A rule: selectors and the declarations they apply.</summary>
    /// <param name="Selectors">The supported selectors.</param>
    /// <param name="Declarations">The declarations in source order.</param>
    /// <param name="Order">The source-order number across all sheets.</param>
    private sealed record CssRule(CssSelector[] Selectors, (string Name, string Value)[] Declarations, int Order);

    /// <summary>The most <c>@media</c> blocks that may be nested in each other.</summary>
    private const int MaxMediaDepth = 8;

    /// <summary>The state of one parse of the style sheets: the media context, the line of the sheet, and what was found.</summary>
    private sealed class CssParse
    {
        /// <summary>The findings by message, in the order they were first made.</summary>
        private readonly Dictionary<string, (string Code, int Count, int Line)> _findings = [];

        /// <summary>Initializes the context.</summary>
        /// <param name="media">The rendering context of the media queries.</param>
        public CssParse(SvgMediaContext media) => Media = media;

        /// <summary>Gets the rendering context of the media queries.</summary>
        public SvgMediaContext Media { get; }

        /// <summary>Gets or sets the line of the <c>style</c> element being parsed.</summary>
        public int Line { get; set; }

        /// <summary>Records an at-rule that is skipped.</summary>
        /// <param name="name">The name of the at-rule, without the <c>@</c>.</param>
        public void Report(string name)
        {
            var message = name switch
            {
                "font-face" => "Dropped CSS at-rule @font-face: CanvasNet resolves fonts itself, so a font face of a style sheet is not loaded.",
                "import" => "Dropped CSS at-rule @import: nothing outside the document is read.",
                _ => $"Dropped CSS at-rule @{name}, which the SVG reader does not support.",
            };
            Add("svg-unsupported-at-rule", message);
        }

        /// <summary>Records a media query that is not evaluated and counts as not matching.</summary>
        /// <param name="problem">The part of the query that is not understood.</param>
        public void ReportQuery(string problem) =>
            Add("svg-unsupported-media-query", $"The media query '{problem}' is not evaluated (an unknown feature or syntax), so its @media rule is dropped.");

        /// <summary>Lists the findings.</summary>
        /// <returns>One finding for each distinct message, with how often it was met and the line of the first.</returns>
        public List<SvgCssFinding> Findings() =>
            [.. _findings.Select(f => new SvgCssFinding(
                f.Value.Code,
                f.Value.Count == 1 ? f.Key : string.Create(CultureInfo.InvariantCulture, $"{f.Key} ({f.Value.Count} times)"),
                f.Value.Line))];

        /// <summary>Adds or counts a finding.</summary>
        /// <param name="code">The finding code.</param>
        /// <param name="message">The message.</param>
        private void Add(string code, string message) =>
            _findings[message] = _findings.TryGetValue(message, out var found) ? found with { Count = found.Count + 1 } : (code, 1, Line);
    }
}

/// <summary>Something a style sheet holds that the cascade does not apply.</summary>
/// <param name="Code">The finding code (<c>svg-unsupported-at-rule</c> or <c>svg-unsupported-media-query</c>).</param>
/// <param name="Message">The description.</param>
/// <param name="Line">The 1-based line of the <c>style</c> element, or 0 when unknown.</param>
internal sealed record SvgCssFinding(string Code, string Message, int Line);
