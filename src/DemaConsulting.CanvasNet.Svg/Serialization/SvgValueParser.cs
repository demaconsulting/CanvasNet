using System.Globalization;
using System.Numerics;
using System.Text;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Geometry;
using DemaConsulting.CanvasNet.Svg.Model;
using DemaConsulting.CanvasNet.Svg.ModelRenderer;
using Path = DemaConsulting.CanvasNet.Geometry.Path;

namespace DemaConsulting.CanvasNet.Svg.Serialization;

/// <summary>
///     The value grammars of SVG and CSS that the reader needs: numbers, lengths, lists, transforms, view boxes,
///     colors, paints, references, font values, and path data.
/// </summary>
/// <remarks>
///     Every method is a total, non-throwing <c>Try</c> parser that returns <see langword="false"/> for a value
///     outside its grammar; the binder decides whether that is a deferred fault, a diagnostic, or ignorable.
///     Numbers must be finite. The class is stateless and thread-safe.
/// </remarks>
internal static class SvgValueParser
{
    /// <summary>Tells whether <paramref name="c"/> is XML/CSS white space.</summary>
    /// <param name="c">The character.</param>
    /// <returns><see langword="true"/> for space, tab, line feed, carriage return, and form feed.</returns>
    public static bool IsSpace(char c) => c is ' ' or '\t' or '\n' or '\r' or '\f';

    /// <summary>Skips white space and at most one comma.</summary>
    /// <param name="s">The text.</param>
    /// <param name="i">The position, advanced past the separators.</param>
    public static void SkipSeparators(string s, ref int i)
    {
        while (i < s.Length && IsSpace(s[i]))
        {
            i++;
        }

        if (i < s.Length && s[i] == ',')
        {
            i++;
            while (i < s.Length && IsSpace(s[i]))
            {
                i++;
            }
        }
    }

    /// <summary>Reads one number at <paramref name="i"/>.</summary>
    /// <param name="s">The text.</param>
    /// <param name="i">The position, advanced past the number on success.</param>
    /// <param name="value">The finite number.</param>
    /// <returns>
    ///     <see langword="true"/> when a number was read; an <c>e</c> that begins a unit (<c>em</c>, <c>ex</c>) is
    ///     not an exponent.
    /// </returns>
    public static bool TryReadNumber(string s, ref int i, out float value)
    {
        value = 0;
        var start = i;
        var p = i;
        if (p < s.Length && s[p] is '+' or '-')
        {
            p++;
        }

        var digits = 0;
        while (p < s.Length && char.IsAsciiDigit(s[p]))
        {
            p++;
            digits++;
        }

        if (p < s.Length && s[p] == '.')
        {
            p++;
            while (p < s.Length && char.IsAsciiDigit(s[p]))
            {
                p++;
                digits++;
            }
        }

        if (digits == 0)
        {
            return false;
        }

        // An exponent needs a digit (after an optional sign), so "1em" is 1 with unit em
        if (p < s.Length && s[p] is 'e' or 'E')
        {
            var q = p + 1;
            if (q < s.Length && s[q] is '+' or '-')
            {
                q++;
            }

            if (q < s.Length && char.IsAsciiDigit(s[q]))
            {
                while (q < s.Length && char.IsAsciiDigit(s[q]))
                {
                    q++;
                }

                p = q;
            }
        }

        if (!float.TryParse(s.AsSpan(start, p - start), NumberStyles.Float, CultureInfo.InvariantCulture, out value) ||
            !float.IsFinite(value))
        {
            return false;
        }

        i = p;
        return true;
    }

    /// <summary>
    ///     Reads one number of a coordinate list (a number list, a point, or path data) with the magnitude bound the
    ///     element renderer applies at that point: a value beyond <see cref="SvgRenderSupport.MaxCoordinateMagnitude"/> is not a
    ///     number there, so the list is malformed.
    /// </summary>
    /// <param name="s">The text.</param>
    /// <param name="i">The position, advanced past the number on success.</param>
    /// <param name="value">The finite number within the bound.</param>
    /// <returns><see langword="true"/> when a number within the bound was read.</returns>
    private static bool TryReadCoordinate(string s, ref int i, out float value) =>
        TryReadNumber(s, ref i, out value) && MathF.Abs(value) <= SvgRenderSupport.MaxCoordinateMagnitude;

    /// <summary>Parses a whole string as one number.</summary>
    /// <param name="text">The text; white space around it is ignored.</param>
    /// <param name="value">The number.</param>
    /// <returns><see langword="true"/> when the text is exactly one finite number.</returns>
    public static bool TryParseNumber(string text, out float value)
    {
        var s = text.Trim();
        var i = 0;
        return TryReadNumber(s, ref i, out value) && i == s.Length;
    }

    /// <summary>Parses a number or a percentage into a 0 to 1 fraction (opacity grammar).</summary>
    /// <param name="text">The text.</param>
    /// <param name="value">The value clamped to 0 to 1.</param>
    /// <returns><see langword="true"/> for a number or a percentage.</returns>
    public static bool TryParseOpacity(string text, out float value)
    {
        var s = text.Trim();
        var percent = s.EndsWith('%');
        if (!TryParseNumber(percent ? s[..^1] : s, out var number))
        {
            value = 0;
            return false;
        }

        value = Math.Clamp(percent ? number / 100f : number, 0f, 1f);
        return true;
    }

    /// <summary>Parses a length: a number with an optional unit, or a symbolic expression.</summary>
    /// <param name="text">The text.</param>
    /// <param name="length">The length.</param>
    /// <returns>
    ///     <see langword="true"/> for a number with a known unit or percent, or a well-formed
    ///     <c>calc()</c>, <c>min()</c>, <c>max()</c>, or <c>clamp()</c> expression.
    /// </returns>
    public static bool TryParseLength(string text, out SvgLength length)
    {
        length = default;
        var s = text.Trim();
        if (s.Length == 0)
        {
            return false;
        }

        // A symbolic expression is kept verbatim once its parentheses balance
        if (IsExpression(s))
        {
            length = new SvgLength(0, SvgUnit.None, s);
            return true;
        }

        var i = 0;
        if (!TryReadNumber(s, ref i, out var value))
        {
            return false;
        }

        var unit = SvgUnit.None;
        if (i < s.Length && !SvgKeywords.Unit.TryParse(s[i..], out unit))
        {
            return false;
        }

        // A unit-bearing number is converted in double precision by the former element renderer, so keep the literal's double
        double? literal = null;
        if (unit is not (SvgUnit.None or SvgUnit.Percent) &&
            double.TryParse(s.AsSpan(0, i), NumberStyles.Float, CultureInfo.InvariantCulture, out var exact))
        {
            literal = exact;
        }

        length = new SvgLength(value, unit, null, literal);
        return true;
    }

    /// <summary>Parses a length that may also be one of the given keywords, kept as an expression.</summary>
    /// <param name="text">The text.</param>
    /// <param name="keywords">The accepted keywords in lower case.</param>
    /// <param name="length">The length, or a symbolic length holding the keyword.</param>
    /// <returns><see langword="true"/> for a length or an accepted keyword.</returns>
    public static bool TryParseLengthOrKeyword(string text, string[] keywords, out SvgLength length)
    {
        var s = text.Trim();
        var keyword = s.ToLowerInvariant();
        if (Array.IndexOf(keywords, keyword) >= 0)
        {
            length = new SvgLength(0, SvgUnit.None, keyword);
            return true;
        }

        return TryParseLength(s, out length);
    }

    /// <summary>Parses a whitespace or comma separated list of lengths.</summary>
    /// <param name="text">The text.</param>
    /// <param name="lengths">The lengths.</param>
    /// <returns><see langword="true"/> when every item is a length and the list is within the limit.</returns>
    public static bool TryParseLengthList(string text, out SvgLength[] lengths)
    {
        var result = new List<SvgLength>();
        var i = 0;
        var s = text.Trim();
        while (i < s.Length)
        {
            var end = i;
            var depth = 0;
            while (end < s.Length && (depth > 0 || (!IsSpace(s[end]) && s[end] != ',')))
            {
                depth += ParenDelta(s[end]);
                end++;
            }

            if (end == i || !TryParseLength(s[i..end], out var length) || result.Count >= SvgLimits.MaxNumberListLength)
            {
                lengths = [];
                return false;
            }

            result.Add(length);
            i = end;
            SkipSeparators(s, ref i);
        }

        lengths = [.. result];
        return true;
    }

    /// <summary>Parses a whitespace or comma separated list of numbers.</summary>
    /// <param name="text">The text.</param>
    /// <param name="numbers">The numbers.</param>
    /// <returns><see langword="true"/> when every item is a number and the list is within the limit.</returns>
    public static bool TryParseNumberList(string text, out float[] numbers)
    {
        var result = new List<float>();
        var s = text.Trim();
        var i = 0;
        while (i < s.Length)
        {
            if (!TryReadCoordinate(s, ref i, out var value) || result.Count >= SvgLimits.MaxNumberListLength)
            {
                numbers = [];
                return false;
            }

            result.Add(value);
            SkipSeparators(s, ref i);
        }

        numbers = [.. result];
        return true;
    }

    /// <summary>Parses a <c>points</c> list; a trailing unpaired number is dropped.</summary>
    /// <remarks>
    ///     A convenience over <see cref="TryCountPoints"/> and <see cref="ReadPoints"/> for a caller that has no
    ///     separate budget to charge: the count is checked against <paramref name="maxPoints"/> before the array is
    ///     allocated, and the array is exactly that size.
    /// </remarks>
    /// <param name="text">The text.</param>
    /// <param name="maxPoints">The most points the caller can afford.</param>
    /// <param name="points">The points.</param>
    /// <param name="budgetExceeded"><see langword="true"/> when the list holds more than <paramref name="maxPoints"/> points.</param>
    /// <returns><see langword="true"/> when the text is a valid number list within the budget.</returns>
    public static bool TryParsePoints(string text, long maxPoints, out Vector2[] points, out bool budgetExceeded)
    {
        points = [];
        if (!TryCountPoints(text, maxPoints, out var count, out budgetExceeded))
        {
            return false;
        }

        points = ReadPoints(text, count);
        return true;
    }

    /// <summary>
    ///     Validates a <c>points</c> list and counts its points without storing any, so the caller can charge the
    ///     document budget before anything is allocated for them.
    /// </summary>
    /// <remarks>
    ///     A point list has no length limit of its own: like the former element renderer, only the geometry budget bounds it.
    ///     The scan stops at the first malformed number, or at the point that would pass <paramref name="maxPoints"/>,
    ///     whichever comes first.
    /// </remarks>
    /// <param name="text">The text.</param>
    /// <param name="maxPoints">The most points the caller can afford.</param>
    /// <param name="count">The number of points (a trailing unpaired number is dropped).</param>
    /// <param name="budgetExceeded"><see langword="true"/> when the list holds more than <paramref name="maxPoints"/> points.</param>
    /// <returns><see langword="true"/> when the text is a valid number list within the budget.</returns>
    public static bool TryCountPoints(string text, long maxPoints, out int count, out bool budgetExceeded)
    {
        // Scan in place rather than trimming, so no copy of a list that can be a million characters long is made
        var i = 0;
        SkipWhiteSpace(text, ref i);
        var numbers = 0L;
        budgetExceeded = false;
        count = 0;
        while (i < text.Length)
        {
            if (!TryReadCoordinate(text, ref i, out _))
            {
                return false;
            }

            SkipPointSeparators(text, ref i);
            numbers++;

            // The second number of a pair completes a point, which must still fit the budget
            if (numbers % 2 == 0 && numbers / 2 > maxPoints)
            {
                budgetExceeded = true;
                return false;
            }
        }

        count = (int)(numbers / 2);
        return true;
    }

    /// <summary>Reads the points of a list that <see cref="TryCountPoints"/> accepted into an array of exactly that size.</summary>
    /// <param name="text">The text, already validated by <see cref="TryCountPoints"/>.</param>
    /// <param name="count">The point count <see cref="TryCountPoints"/> reported.</param>
    /// <returns>The points.</returns>
    public static Vector2[] ReadPoints(string text, int count)
    {
        var points = new Vector2[count];
        var i = 0;
        SkipWhiteSpace(text, ref i);
        for (var p = 0; p < count; p++)
        {
            TryReadCoordinate(text, ref i, out var x);
            SkipPointSeparators(text, ref i);
            TryReadCoordinate(text, ref i, out var y);
            SkipPointSeparators(text, ref i);
            points[p] = new Vector2(x, y);
        }

        return points;
    }

    /// <summary>
    ///     Skips the separators after a point's number and any white space that ends the text, so a list is read as if it
    ///     had been trimmed without copying it.
    /// </summary>
    /// <param name="s">The text.</param>
    /// <param name="i">The position, advanced past the separators and trailing white space.</param>
    private static void SkipPointSeparators(string s, ref int i)
    {
        SkipSeparators(s, ref i);
        var j = i;
        SkipWhiteSpace(s, ref j);
        if (j == s.Length)
        {
            i = j;
        }
    }

    /// <summary>Advances past white space only (a comma is not skipped), as trimming a text would.</summary>
    /// <param name="s">The text.</param>
    /// <param name="i">The position, advanced past the white space.</param>
    private static void SkipWhiteSpace(string s, ref int i)
    {
        while (i < s.Length && char.IsWhiteSpace(s[i]))
        {
            i++;
        }
    }

    /// <summary>Parses a <c>viewBox</c>.</summary>
    /// <param name="text">The text.</param>
    /// <param name="viewBox">The view box.</param>
    /// <returns><see langword="true"/> for exactly four numbers with a positive width and height.</returns>
    public static bool TryParseViewBox(string text, out SvgViewBox viewBox)
    {
        viewBox = default;
        if (!TryParseNumberList(text, out var n) || n.Length != 4 || n[2] <= 0 || n[3] <= 0)
        {
            return false;
        }

        viewBox = new SvgViewBox(n[0], n[1], n[2], n[3]);
        return true;
    }

    /// <summary>Parses a <c>preserveAspectRatio</c>.</summary>
    /// <param name="text">The text, <c>[defer] align [meet|slice]</c>.</param>
    /// <param name="ratio">The value; <c>defer</c> is ignored.</param>
    /// <returns><see langword="true"/> for a known alignment and an optional meet or slice.</returns>
    public static bool TryParseAspectRatio(string text, out SvgAspectRatio ratio)
    {
        ratio = SvgAspectRatio.Default;
        var parts = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var index = parts.Length > 0 && parts[0] == "defer" ? 1 : 0;
        if (parts.Length - index is < 1 or > 2 || !SvgKeywords.Align.TryParse(parts[index], out var align))
        {
            return false;
        }

        var slice = false;
        if (parts.Length - index == 2)
        {
            if (parts[index + 1] == "slice")
            {
                slice = true;
            }
            else if (parts[index + 1] != "meet")
            {
                return false;
            }
        }

        ratio = new SvgAspectRatio(align, slice);
        return true;
    }

    /// <summary>Parses a <c>transform</c> list into one composed matrix.</summary>
    /// <param name="text">The text, such as <c>translate(10 5) rotate(30)</c>.</param>
    /// <param name="matrix">The composed matrix, the first function being the outermost.</param>
    /// <returns><see langword="true"/> when the text is a well-formed list with a finite result.</returns>
    public static bool TryParseTransform(string text, out Matrix3x2 matrix)
    {
        matrix = Matrix3x2.Identity;
        var s = text.Trim();
        var i = 0;
        while (i < s.Length)
        {
            // Read "name(" then the arguments up to ")"
            var nameStart = i;
            while (i < s.Length && char.IsAsciiLetter(s[i]))
            {
                i++;
            }

            var name = s[nameStart..i];
            while (i < s.Length && IsSpace(s[i]))
            {
                i++;
            }

            var close = s.IndexOf(')', i);
            if (name.Length == 0 || i >= s.Length || s[i] != '(' || close < 0 ||
                !TryParseNumberList(s[(i + 1)..close], out var a) || !TryBuildTransform(name, a, out var f))
            {
                return false;
            }

            matrix = Matrix3x2.Multiply(f, matrix);
            i = close + 1;
            SkipSeparators(s, ref i);
        }

        return float.IsFinite(matrix.M11) && float.IsFinite(matrix.M12) && float.IsFinite(matrix.M21) &&
               float.IsFinite(matrix.M22) && float.IsFinite(matrix.M31) && float.IsFinite(matrix.M32);
    }

    /// <summary>Builds the matrix of one transform function.</summary>
    /// <param name="name">The function name.</param>
    /// <param name="a">The arguments.</param>
    /// <param name="matrix">The matrix.</param>
    /// <returns><see langword="false"/> for an unknown function or a wrong argument count.</returns>
    private static bool TryBuildTransform(string name, float[] a, out Matrix3x2 matrix)
    {
        const float Degrees = MathF.PI / 180f;
        matrix = Matrix3x2.Identity;
        switch (name)
        {
            case "matrix" when a.Length == 6:
                matrix = new Matrix3x2(a[0], a[1], a[2], a[3], a[4], a[5]);
                return true;
            case "translate" when a.Length is 1 or 2:
                matrix = Matrix3x2.CreateTranslation(a[0], a.Length == 2 ? a[1] : 0);
                return true;
            case "scale" when a.Length is 1 or 2:
                matrix = Matrix3x2.CreateScale(a[0], a.Length == 2 ? a[1] : a[0]);
                return true;
            case "rotate" when a.Length is 1 or 3:
                matrix = a.Length == 3
                    ? Matrix3x2.CreateRotation(a[0] * Degrees, new Vector2(a[1], a[2]))
                    : Matrix3x2.CreateRotation(a[0] * Degrees);
                return true;
            case "skewX" when a.Length == 1:
                matrix = new Matrix3x2(1, 0, MathF.Tan(a[0] * Degrees), 1, 0, 0);
                return true;
            case "skewY" when a.Length == 1:
                matrix = new Matrix3x2(1, MathF.Tan(a[0] * Degrees), 0, 1, 0, 0);
                return true;
            default:
                return false;
        }
    }

    /// <summary>Parses a color through the core CSS color grammar.</summary>
    /// <param name="text">The text.</param>
    /// <param name="color">The color.</param>
    /// <returns><see langword="true"/> for a color the core parser accepts.</returns>
    public static bool TryParseColor(string text, out Rgba32 color) => CssColor.TryParse(text.Trim(), out color);

    /// <summary>Parses the id of a <c>url(#id)</c> reference.</summary>
    /// <param name="text">The text, optionally followed by more text.</param>
    /// <param name="id">The id without <c>#</c>.</param>
    /// <param name="rest">The text after the closing parenthesis, trimmed.</param>
    /// <returns><see langword="true"/> for <c>url(#id)</c>, with optional quotes.</returns>
    public static bool TryParseUrl(string text, out string id, out string rest)
    {
        id = string.Empty;
        if (!TryParseUrlText(text, out var url, out rest) || url.Length < 2 || url[0] != '#')
        {
            return false;
        }

        id = url[1..];
        return true;
    }

    /// <summary>Parses a <c>url()</c> function and returns the address it holds, whatever it names.</summary>
    /// <param name="text">The text, optionally followed by more text.</param>
    /// <param name="url">The address without the function and the optional quotes; never empty.</param>
    /// <param name="rest">The text after the closing parenthesis, trimmed.</param>
    /// <returns><see langword="true"/> for a <c>url()</c> with an address.</returns>
    private static bool TryParseUrlText(string text, out string url, out string rest)
    {
        url = string.Empty;
        rest = string.Empty;
        var s = text.Trim();
        if (!s.StartsWith("url(", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var close = s.IndexOf(')', StringComparison.Ordinal);
        if (close < 0)
        {
            return false;
        }

        var inner = s[4..close].Trim().Trim('"', '\'').Trim();
        if (inner.Length == 0)
        {
            return false;
        }

        url = inner;
        rest = s[(close + 1)..].Trim();
        return true;
    }

    /// <summary>Parses a reference property value: <c>none</c> or <c>url(#id)</c>.</summary>
    /// <typeparam name="T">The kind of element expected.</typeparam>
    /// <param name="text">The text.</param>
    /// <param name="reference">The reference; default for <c>none</c>.</param>
    /// <returns><see langword="true"/> for <c>none</c> or a same-document url.</returns>
    public static bool TryParseReference<T>(string text, out SvgRef<T>? reference)
        where T : SvgNode
    {
        reference = null;
        var s = text.Trim();
        if (s.Equals("none", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (!TryParseUrl(s, out var id, out var rest) || rest.Length > 0)
        {
            return false;
        }

        reference = new SvgRef<T>(id);
        return true;
    }

    /// <summary>Parses a <c>fill</c> or <c>stroke</c> paint.</summary>
    /// <param name="text">
    ///     The text: <c>none</c>, <c>currentColor</c>, a color, or a <c>url()</c> with an optional fallback (<c>none</c>,
    ///     <c>currentColor</c>, or a color).
    /// </param>
    /// <param name="paint">The paint.</param>
    /// <returns><see langword="true"/> for a valid paint.</returns>
    public static bool TryParsePaint(string text, out SvgPaint paint)
    {
        paint = SvgPaintNone.Instance;
        var s = text.Trim();
        if (s.Equals("none", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (s.Equals("currentcolor", StringComparison.OrdinalIgnoreCase))
        {
            paint = SvgPaintCurrentColor.Instance;
            return true;
        }

        if (TryParseUrlText(s, out var url, out var rest))
        {
            SvgPaint? fallback = null;
            if (rest.Length > 0)
            {
                if (!TryParsePaint(rest, out var parsed) || parsed is SvgPaintReference)
                {
                    return false;
                }

                fallback = parsed;
            }

            // An address in another document is never loaded, so the reference never resolves and the fallback is used
            paint = url.Length > 1 && url[0] == '#'
                ? new SvgPaintReference(new SvgRef<SvgPaintServer>(url[1..]), fallback)
                : new SvgPaintReference(new SvgRef<SvgPaintServer>(string.Empty), fallback, url);
            return true;
        }

        if (TryParseColor(s, out var color))
        {
            paint = new SvgPaintColor(color);
            return true;
        }

        return false;
    }

    /// <summary>Parses a <c>font-family</c> list.</summary>
    /// <remarks>
    ///     A family is a quoted string (single or double quotes, commas, spaces, and quotes allowed inside) or a
    ///     run of identifiers joined by single spaces; CSS escapes (a backslash and a character, or one to six hex
    ///     digits and an optional space) are decoded in both. The comma that separates families is only one outside
    ///     quotes and not escaped. A quoted name that equals a generic family keyword is not told apart from it.
    /// </remarks>
    /// <param name="text">The comma-separated families.</param>
    /// <param name="families">The family names without quotes or escapes.</param>
    /// <returns><see langword="true"/> when at least one family is present.</returns>
    public static bool TryParseFontFamily(string text, out string[] families)
    {
        var list = new List<string>();
        var name = new StringBuilder();
        var i = 0;
        var pendingSpace = false;
        while (i <= text.Length)
        {
            var c = i < text.Length ? text[i] : ',';
            if (c == ',')
            {
                // The end of a family: keep it unless it is empty
                if (name.Length > 0)
                {
                    list.Add(name.ToString());
                }

                name.Clear();
                pendingSpace = false;
                i++;
            }
            else if (IsSpace(c))
            {
                pendingSpace = name.Length > 0;
                i++;
            }
            else
            {
                // A new word of an unquoted name is separated from the previous one by a single space
                if (pendingSpace)
                {
                    name.Append(' ');
                    pendingSpace = false;
                }

                i = c is '"' or '\'' ? ReadQuoted(text, i, name) : ReadUnquoted(text, i, name);

                // A backslash and a newline is no escape in a family name outside quotes (CSS Syntax 3, "consume an escaped
                // code point"): the declaration is invalid
                if (i < 0)
                {
                    families = [];
                    return false;
                }
            }
        }

        families = [.. list];
        return list.Count > 0;
    }

    /// <summary>Reads a quoted string, decoding escapes, from the opening quote to the closing one or the end.</summary>
    /// <param name="text">The text.</param>
    /// <param name="start">The index of the opening quote.</param>
    /// <param name="name">Receives the decoded characters.</param>
    /// <returns>The index after the closing quote.</returns>
    private static int ReadQuoted(string text, int start, StringBuilder name)
    {
        var quote = text[start];
        var i = start + 1;
        while (i < text.Length && text[i] != quote)
        {
            if (text[i] == '\\' && i + 1 < text.Length && text[i + 1] is '\n' or '\r' or '\f')
            {
                // A backslash and a newline in a string is a line continuation: it contributes nothing (CSS Syntax 3)
                i += text[i + 1] == '\r' && i + 2 < text.Length && text[i + 2] == '\n' ? 3 : 2;
                continue;
            }

            i = text[i] == '\\' ? ReadEscape(text, i, name) : AppendChar(text[i], name, i);
        }

        return Math.Min(i + 1, text.Length);
    }

    /// <summary>Reads an unquoted run up to a comma, white space, or quote, decoding escapes.</summary>
    /// <param name="text">The text.</param>
    /// <param name="start">The index of the first character.</param>
    /// <param name="name">Receives the decoded characters.</param>
    /// <returns>The index after the run, or -1 when the run holds a backslash and a newline, which is not an escape.</returns>
    private static int ReadUnquoted(string text, int start, StringBuilder name)
    {
        var i = start;
        while (i < text.Length && text[i] != ',' && !IsSpace(text[i]) && text[i] is not ('"' or '\''))
        {
            if (text[i] == '\\' && i + 1 < text.Length && text[i + 1] is '\n' or '\r' or '\f')
            {
                return -1;
            }

            i = text[i] == '\\' ? ReadEscape(text, i, name) : AppendChar(text[i], name, i);
        }

        return i;
    }

    /// <summary>Appends one character and returns the next index.</summary>
    /// <param name="c">The character.</param>
    /// <param name="name">The text being built.</param>
    /// <param name="index">The character's index.</param>
    /// <returns>The index after the character.</returns>
    private static int AppendChar(char c, StringBuilder name, int index)
    {
        name.Append(c);
        return index + 1;
    }

    /// <summary>Decodes a CSS escape that starts at a backslash.</summary>
    /// <param name="text">The text.</param>
    /// <param name="start">The index of the backslash.</param>
    /// <param name="name">Receives the decoded character.</param>
    /// <returns>The index after the escape.</returns>
    private static int ReadEscape(string text, int start, StringBuilder name)
    {
        var i = start + 1;
        if (i >= text.Length)
        {
            return i;
        }

        // One to six hex digits are a code point, optionally followed by one white space character
        var digits = 0;
        var code = 0;
        while (i < text.Length && digits < 6 && char.IsAsciiHexDigit(text[i]))
        {
            code = (code * 16) + Convert.ToInt32(text[i].ToString(), 16);
            digits++;
            i++;
        }

        if (digits == 0)
        {
            name.Append(text[i]);
            return i + 1;
        }

        if (i < text.Length && IsSpace(text[i]))
        {
            i++;
        }

        name.Append(code is > 0 and <= 0x10FFFF && !(code is >= 0xD800 and <= 0xDFFF) ? char.ConvertFromUtf32(code) : "\uFFFD");
        return i;
    }

    /// <summary>Parses a <c>font-weight</c>.</summary>
    /// <param name="text">A number from 1 to 1000, <c>normal</c>, <c>bold</c>, <c>bolder</c>, or <c>lighter</c>.</param>
    /// <param name="weight">The weight.</param>
    /// <returns><see langword="true"/> for a valid weight.</returns>
    public static bool TryParseFontWeight(string text, out SvgFontWeight weight)
    {
        var s = text.Trim().ToLowerInvariant();
        weight = s switch
        {
            "normal" => new SvgFontWeight(SvgFontWeightKind.Number, 400),
            "bold" => new SvgFontWeight(SvgFontWeightKind.Number, 700),
            "bolder" => new SvgFontWeight(SvgFontWeightKind.Bolder, 0),
            "lighter" => new SvgFontWeight(SvgFontWeightKind.Lighter, 0),
            _ => default,
        };

        if (weight != default)
        {
            return true;
        }

        if (!TryParseNumber(s, out var number) || number is < 1 or > 1000)
        {
            return false;
        }

        weight = new SvgFontWeight(SvgFontWeightKind.Number, number);
        return true;
    }

    /// <summary>Parses a marker <c>orient</c>.</summary>
    /// <param name="text"><c>auto</c>, <c>auto-start-reverse</c>, or an angle with an optional <c>deg</c>, <c>grad</c>, <c>rad</c>, or <c>turn</c>.</param>
    /// <param name="orient">The orientation; an angle with a unit is converted to degrees and marked as having one.</param>
    /// <returns><see langword="true"/> for a valid value.</returns>
    public static bool TryParseOrient(string text, out SvgOrient orient)
    {
        var s = text.Trim();
        orient = default;
        if (string.Equals(s, "auto", StringComparison.OrdinalIgnoreCase))
        {
            orient = new SvgOrient(SvgOrientKind.Auto, 0);
            return true;
        }

        if (string.Equals(s, "auto-start-reverse", StringComparison.OrdinalIgnoreCase))
        {
            orient = new SvgOrient(SvgOrientKind.AutoStartReverse, 0);
            return true;
        }

        // The unit, when there is one; "grad" is listed before "rad", which it ends with
        var unitIndex = Array.FindIndex(OrientUnits, u => s.EndsWith(u.Suffix, StringComparison.OrdinalIgnoreCase));
        var hasUnit = unitIndex >= 0;
        var (suffix, toDegrees) = hasUnit ? OrientUnits[unitIndex] : (string.Empty, 1f);
        if (!TryParseNumber(s[..^suffix.Length], out var angle))
        {
            return false;
        }

        orient = new SvgOrient(SvgOrientKind.Angle, hasUnit ? angle * toDegrees : angle, hasUnit);
        return true;
    }

    /// <summary>The angle units of an <c>orient</c> with the factor to degrees.</summary>
    private static readonly (string Suffix, float ToDegrees)[] OrientUnits =
    [
        ("deg", 1f),
        ("grad", 0.9f),
        ("rad", 180f / MathF.PI),
        ("turn", 360f),
    ];

    /// <summary>Tells whether text is a plain keyword list safe to keep and write back.</summary>
    /// <param name="text">The text.</param>
    /// <param name="keywords">The lower-cased keywords.</param>
    /// <returns><see langword="true"/> for 1 to 64 characters of letters, digits, hyphens, and spaces.</returns>
    public static bool TryParseKeywords(string text, out string keywords)
    {
        keywords = text.Trim().ToLowerInvariant();
        return keywords.Length is > 0 and <= 64 && keywords.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or ' ');
    }

    /// <summary>Tells whether text is a symbolic length expression with balanced parentheses.</summary>
    /// <param name="s">The trimmed text.</param>
    /// <returns><see langword="true"/> for a bounded <c>calc()</c>, <c>min()</c>, <c>max()</c>, or <c>clamp()</c>.</returns>
    private static bool IsExpression(string s)
    {
        if (s.Length > SvgLimits.MaxLengthExpressionLength || !s.EndsWith(')'))
        {
            return false;
        }

        var open = s.IndexOf('(', StringComparison.Ordinal);
        var name = open > 0 ? s[..open] : string.Empty;
        if (open <= 0 || !(name.Equals("calc", StringComparison.OrdinalIgnoreCase) || name.Equals("min", StringComparison.OrdinalIgnoreCase) ||
                           name.Equals("max", StringComparison.OrdinalIgnoreCase) || name.Equals("clamp", StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        // Parentheses must balance and close only at the very end
        var depth = 0;
        for (var i = open; i < s.Length; i++)
        {
            depth += ParenDelta(s[i]);
            if (depth < 0 || (depth == 0 && i < s.Length - 1))
            {
                return false;
            }
        }

        return depth == 0;
    }

    /// <summary>Gets how a character changes the parenthesis nesting depth.</summary>
    /// <param name="c">The character.</param>
    /// <returns>1 for an opening parenthesis, -1 for a closing one, otherwise 0.</returns>
    private static int ParenDelta(char c)
    {
        if (c == '(')
        {
            return 1;
        }

        return c == ')' ? -1 : 0;
    }

    /// <summary>Parses path data into geometry.</summary>
    /// <param name="text">The <c>d</c> attribute.</param>
    /// <param name="maxWork">The most commands the caller can afford; parsing stops before the next one.</param>
    /// <param name="path">The path; relative and shorthand commands are normalized to absolute ones.</param>
    /// <param name="work">The number of commands parsed, for the geometry budget.</param>
    /// <param name="budgetExceeded"><see langword="true"/> when parsing stopped because of <paramref name="maxWork"/>.</param>
    /// <param name="error">A description of the problem when parsing fails.</param>
    /// <returns><see langword="true"/> when the whole text is valid path data.</returns>
    public static bool TryParsePathData(string text, long maxWork, out Path path, out int work, out bool budgetExceeded, out string error)
    {
        var parser = new PathParser(text, maxWork);
        var ok = parser.Parse();
        path = ok ? parser.Result : Path.Empty;
        work = parser.Work;
        budgetExceeded = parser.BudgetExceeded;
        error = parser.Error;
        return ok;
    }

    /// <summary>A single-use parser for one <c>d</c> attribute.</summary>
    private sealed class PathParser
    {
        /// <summary>The text being parsed.</summary>
        private readonly string _s;

        /// <summary>The most commands that may be executed.</summary>
        private readonly long _maxWork;

        /// <summary>The builder collecting the geometry.</summary>
        private readonly PathBuilder _builder = new();

        /// <summary>The scan position.</summary>
        private int _i;

        /// <summary>The current point.</summary>
        private Vector2 _current;

        /// <summary>The start of the current subpath.</summary>
        private Vector2 _start;

        /// <summary>The previous cubic control point, for smooth curves, or <see langword="null"/>.</summary>
        private Vector2? _lastCubic;

        /// <summary>The previous quadratic control point, for smooth curves, or <see langword="null"/>.</summary>
        private Vector2? _lastQuad;

        /// <summary><see langword="true"/> after a close until the next move; a drawing command then starts a subpath.</summary>
        private bool _closed;

        /// <summary>Initializes a parser over <paramref name="text"/>.</summary>
        /// <param name="text">The path data.</param>
        /// <param name="maxWork">The most commands the parser may execute.</param>
        public PathParser(string text, long maxWork)
        {
            _s = text;
            _maxWork = maxWork;
        }

        /// <summary>Gets a value indicating whether parsing stopped because <c>maxWork</c> commands were used.</summary>
        public bool BudgetExceeded { get; private set; }

        /// <summary>Gets the geometry after a successful <see cref="Parse"/>.</summary>
        public Path Result { get; private set; } = Path.Empty;

        /// <summary>Gets the number of commands parsed.</summary>
        public int Work { get; private set; }

        /// <summary>Gets the problem after a failed <see cref="Parse"/>.</summary>
        public string Error { get; private set; } = string.Empty;

        /// <summary>Parses the whole text.</summary>
        /// <returns><see langword="true"/> on success.</returns>
        public bool Parse()
        {
            // The first command must be a move; every command letter may repeat with further argument groups
            var started = false;
            var command = '\0';
            while (true)
            {
                SkipSeparators(_s, ref _i);
                if (_i >= _s.Length)
                {
                    break;
                }

                var c = _s[_i];
                if (char.IsAsciiLetter(c))
                {
                    command = c;
                    _i++;
                }
                else if (command == '\0' || command is 'Z' or 'z')
                {
                    return Fail("expected a command letter");
                }
                else if (command is 'M' or 'm')
                {
                    // Extra pairs after a move are implicit line-to commands
                    command = command == 'M' ? 'L' : 'l';
                }

                if (!started && command is not ('M' or 'm'))
                {
                    return Fail("path data must begin with a move-to");
                }

                started = true;

                // Stop before executing a command the document budget cannot afford, so no over-budget
                // geometry is ever appended to the builder
                if (Work >= _maxWork)
                {
                    BudgetExceeded = true;
                    return Fail("the geometry budget of the document is exhausted");
                }

                if (!Execute(command))
                {
                    return false;
                }

                // Every command is charged, so the caller can charge the document budget with the total
                Work++;
            }

            Result = _builder.Build();
            return true;
        }

        /// <summary>Executes one command with its arguments.</summary>
        /// <param name="command">The command letter.</param>
        /// <returns><see langword="true"/> on success.</returns>
        private bool Execute(char command)
        {
            var relative = char.IsAsciiLetterLower(command);
            var origin = relative ? _current : Vector2.Zero;
            switch (char.ToUpperInvariant(command))
            {
                case 'M':
                    return Number2(out var m) && Move(origin + m);
                case 'L':
                    return Number2(out var l) && Line(origin + l);
                case 'H':
                    return Num(out var h) && Line(new Vector2(relative ? _current.X + h : h, _current.Y));
                case 'V':
                    return Num(out var v) && Line(new Vector2(_current.X, relative ? _current.Y + v : v));
                case 'C':
                    return Number2(out var c1) && Number2(out var c2) && Number2(out var e) &&
                           Cubic(origin + c1, origin + c2, origin + e);
                case 'S':
                    return Number2(out var s2) && Number2(out var se) &&
                           Cubic(_lastCubic is { } p ? (2 * _current) - p : _current, origin + s2, origin + se);
                case 'Q':
                    return Number2(out var q1) && Number2(out var qe) && Quad(origin + q1, origin + qe);
                case 'T':
                    return Number2(out var te) &&
                           Quad(_lastQuad is { } tp ? (2 * _current) - tp : _current, origin + te);
                case 'A':
                    return Arc(origin);
                case 'Z':
                    return Close();
                default:
                    return Fail($"unknown command '{command}'");
            }
        }

        /// <summary>Starts a subpath at <paramref name="to"/>.</summary>
        /// <param name="to">The new current point.</param>
        /// <returns>Always <see langword="true"/>.</returns>
        private bool Move(Vector2 to)
        {
            _builder.MoveTo(to);
            _current = _start = to;
            _lastCubic = _lastQuad = null;
            _closed = false;
            return true;
        }

        /// <summary>Starts an implicit subpath after a close, as the specification requires.</summary>
        private void ResumeAfterClose()
        {
            if (_closed)
            {
                _builder.MoveTo(_start);
                _current = _start;
                _closed = false;
            }
        }

        /// <summary>Draws a line to <paramref name="to"/>.</summary>
        /// <param name="to">The end point.</param>
        /// <returns>Always <see langword="true"/>.</returns>
        private bool Line(Vector2 to)
        {
            ResumeAfterClose();
            _builder.LineTo(to);
            _current = to;
            _lastCubic = _lastQuad = null;
            return true;
        }

        /// <summary>Draws a cubic curve.</summary>
        /// <param name="c1">The first control point.</param>
        /// <param name="c2">The second control point.</param>
        /// <param name="to">The end point.</param>
        /// <returns>Always <see langword="true"/>.</returns>
        private bool Cubic(Vector2 c1, Vector2 c2, Vector2 to)
        {
            ResumeAfterClose();
            _builder.CubicBezierTo(c1, c2, to);
            _current = to;
            _lastCubic = c2;
            _lastQuad = null;
            return true;
        }

        /// <summary>Draws a quadratic curve.</summary>
        /// <param name="control">The control point.</param>
        /// <param name="to">The end point.</param>
        /// <returns>Always <see langword="true"/>.</returns>
        private bool Quad(Vector2 control, Vector2 to)
        {
            ResumeAfterClose();
            _builder.QuadraticBezierTo(control, to);
            _current = to;
            _lastQuad = control;
            _lastCubic = null;
            return true;
        }

        /// <summary>Reads and draws an elliptical arc, whose flags may be written without separators.</summary>
        /// <param name="origin">The offset for a relative command.</param>
        /// <returns><see langword="true"/> on success.</returns>
        private bool Arc(Vector2 origin)
        {
            if (!Number2(out var radius) || !Num(out var rotation) || !Flag(out var large) || !Flag(out var sweep) ||
                !Number2(out var end))
            {
                return false;
            }

            ResumeAfterClose();
            _builder.ArcTo(new Vector2(MathF.Abs(radius.X), MathF.Abs(radius.Y)), rotation, large, sweep, origin + end);
            _current = origin + end;
            _lastCubic = _lastQuad = null;
            return true;
        }

        /// <summary>Closes the current subpath.</summary>
        /// <returns>Always <see langword="true"/>.</returns>
        private bool Close()
        {
            if (!_closed)
            {
                _builder.Close();
            }

            _current = _start;
            _closed = true;
            _lastCubic = _lastQuad = null;
            return true;
        }

        /// <summary>Reads one number.</summary>
        /// <param name="value">The number.</param>
        /// <returns><see langword="true"/> on success; otherwise the error is set.</returns>
        private bool Num(out float value)
        {
            SkipSeparators(_s, ref _i);
            return TryReadCoordinate(_s, ref _i, out value) || Fail("expected a number");
        }

        /// <summary>Reads two numbers as a point.</summary>
        /// <param name="value">The point.</param>
        /// <returns><see langword="true"/> on success.</returns>
        private bool Number2(out Vector2 value)
        {
            value = default;
            if (!Num(out var x) || !Num(out var y))
            {
                return false;
            }

            value = new Vector2(x, y);
            return true;
        }

        /// <summary>Reads a single-character arc flag, <c>0</c> or <c>1</c>.</summary>
        /// <param name="value">The flag.</param>
        /// <returns><see langword="true"/> on success.</returns>
        private bool Flag(out bool value)
        {
            SkipSeparators(_s, ref _i);
            value = false;
            if (_i >= _s.Length || _s[_i] is not ('0' or '1'))
            {
                return Fail("expected an arc flag");
            }

            value = _s[_i++] == '1';
            return true;
        }

        /// <summary>Records a failure.</summary>
        /// <param name="message">The problem.</param>
        /// <returns>Always <see langword="false"/>.</returns>
        private bool Fail(string message)
        {
            Error = string.Create(CultureInfo.InvariantCulture, $"Malformed path data at position {_i}: {message}.");
            return false;
        }
    }
}
