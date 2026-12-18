using System.Globalization;

namespace DemaConsulting.CanvasNet.Svg.Serialization;

/// <summary>
///     The static rendering context a <c>@media</c> query of a style sheet is evaluated against.
/// </summary>
/// <param name="Width">The width of the viewport in CSS pixels: the document's own size.</param>
/// <param name="Height">The height of the viewport in CSS pixels.</param>
internal readonly record struct SvgMediaContext(double Width, double Height)
{
    /// <summary>Gets the context of a document that gives no size: the replaced-element default of 300 by 150.</summary>
    public static SvgMediaContext Default { get; } = new(300, 150);
}

/// <summary>
///     Evaluates the media queries of <c>@media</c> rules for the static rendering of an SVG document, the way an SVG
///     image is drawn: a screen with a viewport of the size of the document.
/// </summary>
/// <remarks>
///     <para>
///         The media types <c>all</c> and <c>screen</c> match; <c>print</c>, <c>speech</c>, and any other type do not. The
///         features that are evaluated are <c>width</c>, <c>height</c>, <c>aspect-ratio</c>, <c>orientation</c>,
///         <c>resolution</c> (1 dppx, 96 dpi), <c>color</c> (8 bits), <c>monochrome</c> and <c>color-index</c> (0),
///         <c>grid</c> (0), <c>prefers-color-scheme</c> (<c>light</c>), <c>prefers-reduced-motion</c>,
///         <c>prefers-contrast</c>, and <c>prefers-reduced-transparency</c> (<c>no-preference</c>), <c>forced-colors</c>
///         and <c>inverted-colors</c> (<c>none</c>), <c>hover</c>, <c>any-hover</c>, <c>pointer</c>, <c>any-pointer</c>,
///         <c>update</c>, and <c>scripting</c> (<c>none</c>, as an image has no input and no script), each with <c>min-</c>
///         and <c>max-</c> where the feature is a range. <c>not</c>, <c>only</c>, <c>and</c>, and a comma (or) are
///         understood. A query that uses anything else (the range syntax <c>(width &gt;= 600px)</c>, <c>or</c> between
///         conditions, an unknown feature) counts as not matching and is reported, so the reader can tell that a rule was left
///         out for that reason.
///     </para>
/// </remarks>
internal static class SvgCssMedia
{
    /// <summary>The tolerance of an equality comparison of a feature value.</summary>
    private const double Epsilon = 1e-6;

    /// <summary>Evaluates a media query list.</summary>
    /// <param name="prelude">The text between <c>@media</c> and the brace; empty matches.</param>
    /// <param name="context">The rendering context.</param>
    /// <param name="problem">The first part of a query that is not evaluated, or <see langword="null"/> when all were.</param>
    /// <returns><see langword="true"/> when any query of the list matches.</returns>
    public static bool Matches(string prelude, SvgMediaContext context, out string? problem)
    {
        problem = null;
        var text = prelude.Trim().ToLowerInvariant();
        if (text.Length == 0)
        {
            return true;
        }

        var any = false;
        foreach (var query in SplitList(text))
        {
            // Every query is evaluated so that the first problem is reported whichever query matched
            if (EvaluateQuery(query.Trim(), context, ref problem))
            {
                any = true;
            }
        }

        return any;
    }

    /// <summary>Splits a query list at its commas outside parentheses.</summary>
    /// <param name="text">The list.</param>
    /// <returns>The queries.</returns>
    private static List<string> SplitList(string text)
    {
        var parts = new List<string>();
        var depth = 0;
        var start = 0;
        for (var i = 0; i < text.Length; i++)
        {
            switch (text[i])
            {
                case '(':
                    depth++;
                    break;
                case ')':
                    depth = Math.Max(0, depth - 1);
                    break;
                case ',' when depth == 0:
                    parts.Add(text[start..i]);
                    start = i + 1;
                    break;
                default:
                    break;
            }
        }

        parts.Add(text[start..]);
        return parts;
    }

    /// <summary>Evaluates one media query.</summary>
    /// <param name="query">The query, in lower case.</param>
    /// <param name="context">The rendering context.</param>
    /// <param name="problem">Receives the first part that is not evaluated.</param>
    /// <returns><see langword="true"/> when the query matches.</returns>
    private static bool EvaluateQuery(string query, SvgMediaContext context, ref string? problem)
    {
        var i = 0;
        var negate = false;
        var word = ReadWord(query, ref i);
        if (word == "not")
        {
            negate = true;
            word = ReadWord(query, ref i);
        }
        else if (word == "only")
        {
            word = ReadWord(query, ref i);
        }

        // A query is a type with conditions, or conditions alone (which have the type all)
        var conditionsOnly = word.Length == 0;
        if (conditionsOnly && (i >= query.Length || query[i] != '('))
        {
            problem ??= query;
            return false;
        }

        var result = conditionsOnly || word is "all" or "screen";
        var first = conditionsOnly;
        while (true)
        {
            SkipWhiteSpace(query, ref i);
            if (i >= query.Length)
            {
                break;
            }

            if (!first)
            {
                var keyword = ReadWord(query, ref i);
                if (keyword != "and")
                {
                    problem ??= query;
                    return false;
                }

                SkipWhiteSpace(query, ref i);
            }

            first = false;
            var close = i < query.Length && query[i] == '(' ? FindClose(query, i) : -1;
            if (close < 0)
            {
                problem ??= query;
                return false;
            }

            var feature = query[(i + 1)..close].Trim();
            i = close + 1;
            var value = EvaluateFeature(feature, context, out var known);
            if (!known)
            {
                problem ??= $"({feature})";
                return false;
            }

            result &= value;
        }

        return negate ? !result : result;
    }

    /// <summary>Evaluates a feature test.</summary>
    /// <param name="feature">The text inside the parentheses.</param>
    /// <param name="context">The rendering context.</param>
    /// <param name="known">Receives <see langword="false"/> when the feature or its value is not understood.</param>
    /// <returns>Whether the feature holds.</returns>
    private static bool EvaluateFeature(string feature, SvgMediaContext context, out bool known)
    {
        known = true;
        string name;
        string? value = null;
        var colon = feature.IndexOf(':', StringComparison.Ordinal);
        if (colon >= 0)
        {
            name = feature[..colon].Trim();
            value = feature[(colon + 1)..].Trim();
        }
        else if (feature.AsSpan().IndexOfAny('<', '>', '=') >= 0 || feature.Contains(' ', StringComparison.Ordinal))
        {
            known = false;
            return false;
        }
        else
        {
            name = feature;
        }

        var baseName = name.StartsWith("min-", StringComparison.Ordinal) || name.StartsWith("max-", StringComparison.Ordinal) ? name[4..] : name;
        switch (baseName)
        {
            case "width":
                return Range(name, baseName, context.Width, value, ParseLength, out known);
            case "height":
                return Range(name, baseName, context.Height, value, ParseLength, out known);
            case "aspect-ratio":
                return Range(name, baseName, context.Width / context.Height, value, ParseRatio, out known);
            case "resolution":
                return Range(name, baseName, 1, value, ParseResolution, out known);
            case "color":
                return Range(name, baseName, 8, value, ParseNumber, out known);
            case "monochrome":
            case "color-index":
            case "grid":
                return Range(name, baseName, 0, value, ParseNumber, out known);
            default:
                break;
        }

        // The remaining features are keywords and have no min- or max- form
        if (name != baseName)
        {
            known = false;
            return false;
        }

        switch (name)
        {
            case "orientation":
                if (value is null)
                {
                    return true;
                }

                return Keyword(value, context.Height >= context.Width ? "portrait" : "landscape", ["portrait", "landscape"], out known);
            case "prefers-color-scheme":
                return Keyword(value, "light", ["light", "dark"], out known);
            case "prefers-reduced-motion":
            case "prefers-reduced-transparency":
                return Keyword(value, "no-preference", ["no-preference", "reduce"], out known);
            case "prefers-contrast":
                return Keyword(value, "no-preference", ["no-preference", "more", "less", "custom"], out known);
            case "forced-colors":
                return Keyword(value, "none", ["none", "active"], out known);
            case "inverted-colors":
                return Keyword(value, "none", ["none", "inverted"], out known);
            case "hover":
            case "any-hover":
                return Keyword(value, "none", ["none", "hover"], out known);
            case "pointer":
            case "any-pointer":
                return Keyword(value, "none", ["none", "coarse", "fine"], out known);
            case "update":
                return Keyword(value, "none", ["none", "slow", "fast"], out known);
            case "scripting":
                return Keyword(value, "none", ["none", "initial-only", "enabled"], out known);
            default:
                known = false;
                return false;
        }
    }

    /// <summary>Tests a keyword feature.</summary>
    /// <param name="value">The value written, or <see langword="null"/> for the boolean form.</param>
    /// <param name="actual">The value of the rendering context.</param>
    /// <param name="allowed">The values of the feature.</param>
    /// <param name="known">Receives <see langword="false"/> when the value is not one of <paramref name="allowed"/>.</param>
    /// <returns>Whether the feature has the value; the boolean form holds when the value is not the first (the initial one).</returns>
    private static bool Keyword(string? value, string actual, string[] allowed, out bool known)
    {
        known = value is null || Array.IndexOf(allowed, value) >= 0;
        if (!known)
        {
            return false;
        }

        // The boolean form of a feature holds when it does not have its first value ("none", "no-preference", "light")
        if (value is null)
        {
            return actual != allowed[0];
        }

        return actual == value;
    }

    /// <summary>Tests a range feature: <c>name</c>, <c>min-name</c>, or <c>max-name</c>.</summary>
    /// <param name="name">The name as written, with its prefix.</param>
    /// <param name="baseName">The name without the prefix.</param>
    /// <param name="actual">The value of the rendering context.</param>
    /// <param name="value">The value written, or <see langword="null"/> for the boolean form.</param>
    /// <param name="parse">Reads the value.</param>
    /// <param name="known">Receives <see langword="false"/> when the value is not understood.</param>
    /// <returns>Whether the test holds.</returns>
    private static bool Range(string name, string baseName, double actual, string? value, Func<string, double?> parse, out bool known)
    {
        known = true;
        if (value is null)
        {
            // The boolean form holds when the feature is not zero; the prefixed forms need a value
            known = name == baseName;
            return known && Math.Abs(actual) > Epsilon;
        }

        if (parse(value) is not { } expected)
        {
            known = false;
            return false;
        }

        if (name.StartsWith("min-", StringComparison.Ordinal))
        {
            return actual >= expected - Epsilon;
        }

        return name.StartsWith("max-", StringComparison.Ordinal) ? actual <= expected + Epsilon : Math.Abs(actual - expected) <= Epsilon;
    }

    /// <summary>Reads a number.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The number, or <see langword="null"/>.</returns>
    private static double? ParseNumber(string text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && double.IsFinite(number) ? number : null;

    /// <summary>Reads a length in CSS pixels.</summary>
    /// <param name="text">The text: a number with <c>px</c>, <c>em</c>, <c>rem</c>, <c>pt</c>, <c>pc</c>, <c>in</c>, <c>cm</c>, <c>mm</c>, or <c>q</c>, or zero.</param>
    /// <returns>The length, or <see langword="null"/>.</returns>
    private static double? ParseLength(string text)
    {
        var (number, unit) = SplitUnit(text);
        if (number is null)
        {
            return null;
        }

        double? factor = unit switch
        {
            "px" => 1,
            "em" or "rem" => 16,
            "pt" => 4.0 / 3,
            "pc" => 16,
            "in" => 96,
            "cm" => 96 / 2.54,
            "mm" => 96 / 25.4,
            "q" => 96 / 101.6,
            "" when Math.Abs(number.Value) < Epsilon => 1,
            _ => null,
        };
        return factor is { } f ? number.Value * f : null;
    }

    /// <summary>Reads a resolution in dots per pixel.</summary>
    /// <param name="text">The text: a number with <c>dppx</c>, <c>x</c>, <c>dpi</c>, or <c>dpcm</c>.</param>
    /// <returns>The resolution, or <see langword="null"/>.</returns>
    private static double? ParseResolution(string text)
    {
        var (number, unit) = SplitUnit(text);
        if (number is null)
        {
            return null;
        }

        double? factor = unit switch
        {
            "dppx" or "x" => 1,
            "dpi" => 1.0 / 96,
            "dpcm" => 2.54 / 96,
            _ => null,
        };
        return factor is { } f ? number.Value * f : null;
    }

    /// <summary>Reads a ratio.</summary>
    /// <param name="text">The text: <c>w / h</c>, or a number.</param>
    /// <returns>The ratio, or <see langword="null"/>.</returns>
    private static double? ParseRatio(string text)
    {
        var slash = text.IndexOf('/', StringComparison.Ordinal);
        if (slash < 0)
        {
            return ParseNumber(text);
        }

        return ParseNumber(text[..slash].Trim()) is { } w && ParseNumber(text[(slash + 1)..].Trim()) is { } h && h > 0 ? w / h : null;
    }

    /// <summary>Splits a number and its unit.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The number, or <see langword="null"/> when there is none, and the unit in lower case.</returns>
    private static (double? Number, string Unit) SplitUnit(string text)
    {
        var end = 0;
        while (end < text.Length && (char.IsDigit(text[end]) || text[end] == '.' || (end == 0 && text[end] is '+' or '-')))
        {
            end++;
        }

        return (ParseNumber(text[..end]), text[end..].Trim());
    }

    /// <summary>Reads a word of letters, digits, and hyphens after white space.</summary>
    /// <param name="text">The text.</param>
    /// <param name="i">The position; moved past the word.</param>
    /// <returns>The word, which is empty when a parenthesis or the end is next.</returns>
    private static string ReadWord(string text, ref int i)
    {
        SkipWhiteSpace(text, ref i);
        var start = i;
        while (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] is '-' or '_'))
        {
            i++;
        }

        return text[start..i];
    }

    /// <summary>Moves past white space.</summary>
    /// <param name="text">The text.</param>
    /// <param name="i">The position.</param>
    private static void SkipWhiteSpace(string text, ref int i)
    {
        while (i < text.Length && char.IsWhiteSpace(text[i]))
        {
            i++;
        }
    }

    /// <summary>Finds the parenthesis that closes the one at <paramref name="open"/>.</summary>
    /// <param name="text">The text.</param>
    /// <param name="open">The index of the opening parenthesis.</param>
    /// <returns>The index of the closing one, or -1.</returns>
    private static int FindClose(string text, int open)
    {
        var depth = 0;
        for (var i = open; i < text.Length; i++)
        {
            if (text[i] == '(')
            {
                depth++;
            }
            else if (text[i] == ')')
            {
                depth--;
            }
            if (depth == 0)
            {
                return i;
            }
        }

        return -1;
    }
}
