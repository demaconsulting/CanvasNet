using System.Collections.Frozen;
using System.Globalization;

namespace DemaConsulting.CanvasNet.Canvas;

/// <summary>
///     Parses and formats CSS colors as <see cref="Rgba32"/> values.
/// </summary>
/// <remarks>
///     <para>
///         This is the one CSS color grammar shared by every CanvasNet package, so a color written in a style sheet,
///         a chart specification or a command line means the same pixel everywhere. The forms accepted by
///         <see cref="TryParse"/> are:
///     </para>
///     <list type="bullet">
///         <item><description>hexadecimal: <c>#rgb</c>, <c>#rgba</c>, <c>#rrggbb</c>, <c>#rrggbbaa</c> (a short digit is doubled: <c>#f80</c> is <c>#ff8800</c>; the alpha pair comes last, as in CSS, unlike <see cref="Rgba32.Parse(string)"/>);</description></item>
///         <item><description>the 148 CSS named colors (including <c>rebeccapurple</c> and the <c>grey</c> spellings) and <c>transparent</c>, in any letter case;</description></item>
///         <item><description><c>rgb()</c> and <c>rgba()</c> with three channels as numbers (0 to 255) or percentages, and an optional alpha as a number (0 to 1) or a percentage, in the comma syntax (<c>rgba(10, 20, 30, 0.5)</c>) or the space syntax with an optional slash before the alpha (<c>rgb(10 20 30 / 50%)</c>); the two syntaxes are not mixed;</description></item>
///         <item><description><c>hsl()</c> and <c>hsla()</c> with a hue in degrees (a number, or with the unit <c>deg</c>, <c>rad</c>, <c>grad</c> or <c>turn</c>), saturation and lightness as percentages (the space syntax also takes numbers), and the same alpha forms.</description></item>
///     </list>
///     <para>
///         Out-of-range channels are clamped, as CSS specifies; fractions are rounded half away from zero, and an
///         <c>hsl()</c> color is converted to RGB as browsers convert it (each channel kept and scaled in single
///         precision before it is rounded). The
///         pixel type holds straight (not premultiplied) alpha, so <c>rgba(255,0,0,0.5)</c> is
///         <c>(255, 0, 0, 128)</c>. Parsing is culture invariant and never throws for bad text: <see cref="TryParse"/>
///         returns <see langword="false"/>. Callers that accept a narrower grammar (for example names and hexadecimal
///         digits only) combine <see cref="TryGetNamedColor"/> and <see cref="TryParseHex"/> themselves.
///     </para>
///     <para>
///         The class is stateless apart from an immutable table that is built once, and is thread-safe.
///     </para>
/// </remarks>
public static class CssColor
{
    /// <summary>
    ///     The CSS named colors as PascalCase names and <c>0xRRGGBB</c> values; the table is built from numbers and
    ///     camel-case word parts so that no unusual all-lower-case spelling needs special handling by the spell checker.
    ///     The lookup table is case-insensitive.
    /// </summary>
    private static readonly (string Name, int Rgb)[] NamedColors =
    [
        ("AliceBlue", 0xF0F8FF),
        ("AntiqueWhite", 0xFAEBD7),
        ("Aqua", 0x00FFFF),
        ("AquaMarine", 0x7FFFD4),
        ("Azure", 0xF0FFFF),
        ("Beige", 0xF5F5DC),
        ("Bisque", 0xFFE4C4),
        ("Black", 0x000000),
        ("BlanchedAlmond", 0xFFEBCD),
        ("Blue", 0x0000FF),
        ("BlueViolet", 0x8A2BE2),
        ("Brown", 0xA52A2A),
        ("BurlyWood", 0xDEB887),
        ("CadetBlue", 0x5F9EA0),
        ("Chartreuse", 0x7FFF00),
        ("Chocolate", 0xD2691E),
        ("Coral", 0xFF7F50),
        ("CornFlowerBlue", 0x6495ED),
        ("CornSilk", 0xFFF8DC),
        ("Crimson", 0xDC143C),
        ("Cyan", 0x00FFFF),
        ("DarkBlue", 0x00008B),
        ("DarkCyan", 0x008B8B),
        ("DarkGoldenRod", 0xB8860B),
        ("DarkGray", 0xA9A9A9),
        ("DarkGreen", 0x006400),
        ("DarkGrey", 0xA9A9A9),
        ("DarkKhaki", 0xBDB76B),
        ("DarkMagenta", 0x8B008B),
        ("DarkOliveGreen", 0x556B2F),
        ("DarkOrange", 0xFF8C00),
        ("DarkOrchid", 0x9932CC),
        ("DarkRed", 0x8B0000),
        ("DarkSalmon", 0xE9967A),
        ("DarkSeaGreen", 0x8FBC8F),
        ("DarkSlateBlue", 0x483D8B),
        ("DarkSlateGray", 0x2F4F4F),
        ("DarkSlateGrey", 0x2F4F4F),
        ("DarkTurquoise", 0x00CED1),
        ("DarkViolet", 0x9400D3),
        ("DeepPink", 0xFF1493),
        ("DeepSkyBlue", 0x00BFFF),
        ("DimGray", 0x696969),
        ("DimGrey", 0x696969),
        ("DodgerBlue", 0x1E90FF),
        ("FireBrick", 0xB22222),
        ("FloralWhite", 0xFFFAF0),
        ("ForestGreen", 0x228B22),
        ("Fuchsia", 0xFF00FF),
        ("Gainsboro", 0xDCDCDC),
        ("GhostWhite", 0xF8F8FF),
        ("Gold", 0xFFD700),
        ("GoldenRod", 0xDAA520),
        ("Gray", 0x808080),
        ("Green", 0x008000),
        ("GreenYellow", 0xADFF2F),
        ("Grey", 0x808080),
        ("HoneyDew", 0xF0FFF0),
        ("HotPink", 0xFF69B4),
        ("IndianRed", 0xCD5C5C),
        ("Indigo", 0x4B0082),
        ("Ivory", 0xFFFFF0),
        ("Khaki", 0xF0E68C),
        ("Lavender", 0xE6E6FA),
        ("LavenderBlush", 0xFFF0F5),
        ("LawnGreen", 0x7CFC00),
        ("LemonChiffon", 0xFFFACD),
        ("LightBlue", 0xADD8E6),
        ("LightCoral", 0xF08080),
        ("LightCyan", 0xE0FFFF),
        ("LightGoldenRodYellow", 0xFAFAD2),
        ("LightGray", 0xD3D3D3),
        ("LightGreen", 0x90EE90),
        ("LightGrey", 0xD3D3D3),
        ("LightPink", 0xFFB6C1),
        ("LightSalmon", 0xFFA07A),
        ("LightSeaGreen", 0x20B2AA),
        ("LightSkyBlue", 0x87CEFA),
        ("LightSlateGray", 0x778899),
        ("LightSlateGrey", 0x778899),
        ("LightSteelBlue", 0xB0C4DE),
        ("LightYellow", 0xFFFFE0),
        ("Lime", 0x00FF00),
        ("LimeGreen", 0x32CD32),
        ("Linen", 0xFAF0E6),
        ("Magenta", 0xFF00FF),
        ("Maroon", 0x800000),
        ("MediumAquaMarine", 0x66CDAA),
        ("MediumBlue", 0x0000CD),
        ("MediumOrchid", 0xBA55D3),
        ("MediumPurple", 0x9370DB),
        ("MediumSeaGreen", 0x3CB371),
        ("MediumSlateBlue", 0x7B68EE),
        ("MediumSpringGreen", 0x00FA9A),
        ("MediumTurquoise", 0x48D1CC),
        ("MediumVioletRed", 0xC71585),
        ("MidnightBlue", 0x191970),
        ("MintCream", 0xF5FFFA),
        ("MistyRose", 0xFFE4E1),
        ("Moccasin", 0xFFE4B5),
        ("NavajoWhite", 0xFFDEAD),
        ("Navy", 0x000080),
        ("OldLace", 0xFDF5E6),
        ("Olive", 0x808000),
        ("OliveDrab", 0x6B8E23),
        ("Orange", 0xFFA500),
        ("OrangeRed", 0xFF4500),
        ("Orchid", 0xDA70D6),
        ("PaleGoldenRod", 0xEEE8AA),
        ("PaleGreen", 0x98FB98),
        ("PaleTurquoise", 0xAFEEEE),
        ("PaleVioletRed", 0xDB7093),
        ("PapayaWhip", 0xFFEFD5),
        ("PeachPuff", 0xFFDAB9),
        ("Peru", 0xCD853F),
        ("Pink", 0xFFC0CB),
        ("Plum", 0xDDA0DD),
        ("PowderBlue", 0xB0E0E6),
        ("Purple", 0x800080),
        ("RebeccaPurple", 0x663399),
        ("Red", 0xFF0000),
        ("RosyBrown", 0xBC8F8F),
        ("RoyalBlue", 0x4169E1),
        ("SaddleBrown", 0x8B4513),
        ("Salmon", 0xFA8072),
        ("SandyBrown", 0xF4A460),
        ("SeaGreen", 0x2E8B57),
        ("SeaShell", 0xFFF5EE),
        ("Sienna", 0xA0522D),
        ("Silver", 0xC0C0C0),
        ("SkyBlue", 0x87CEEB),
        ("SlateBlue", 0x6A5ACD),
        ("SlateGray", 0x708090),
        ("SlateGrey", 0x708090),
        ("Snow", 0xFFFAFA),
        ("SpringGreen", 0x00FF7F),
        ("SteelBlue", 0x4682B4),
        ("Tan", 0xD2B48C),
        ("Teal", 0x008080),
        ("Thistle", 0xD8BFD8),
        ("Tomato", 0xFF6347),
        ("Turquoise", 0x40E0D0),
        ("Violet", 0xEE82EE),
        ("Wheat", 0xF5DEB3),
        ("White", 0xFFFFFF),
        ("WhiteSmoke", 0xF5F5F5),
        ("Yellow", 0xFFFF00),
        ("YellowGreen", 0x9ACD32),
    ];

    /// <summary>The named colors by case-insensitive name, <c>transparent</c> included; built once and never changed.</summary>
    private static readonly FrozenDictionary<string, Rgba32> Named = BuildNamedColors();

    /// <summary>Gets the number of CSS named colors that are recognized, <c>transparent</c> not included.</summary>
    public static int NamedColorCount => Named.Count - 1;

    /// <summary>
    ///     Parses a CSS color.
    /// </summary>
    /// <param name="text">The color text, for example <c>#4c78a8</c>, <c>steelblue</c> or <c>rgba(0, 0, 0, 0.5)</c>; surrounding white space is ignored.</param>
    /// <param name="color">The color when the text is valid; otherwise the default value.</param>
    /// <returns><see langword="true"/> when the text is a supported color; <see langword="false"/> for null, <c>none</c> and any other text.</returns>
    public static bool TryParse(string? text, out Rgba32 color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var span = text.AsSpan().Trim();
        if (span[0] == '#')
        {
            return TryParseHex(span[1..], out color);
        }

        var open = span.IndexOf('(');
        if (open < 0)
        {
            return Named.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(span, out color);
        }

        if (span[^1] != ')')
        {
            return false;
        }

        var name = span[..open].Trim().ToString().ToLowerInvariant();
        var arguments = span[(open + 1)..^1].ToString();
        return name switch
        {
            "rgb" or "rgba" => TryParseRgb(arguments, out color),
            "hsl" or "hsla" => TryParseHsl(arguments, out color),
            _ => false,
        };
    }

    /// <summary>
    ///     Parses a CSS color and fails loudly on bad text.
    /// </summary>
    /// <param name="text">The color text, in any form <see cref="TryParse"/> accepts.</param>
    /// <returns>The color.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="FormatException">Thrown when the text is not a supported color.</exception>
    public static Rgba32 Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return TryParse(text, out var color) ? color : throw new FormatException($"'{text}' is not a supported CSS color.");
    }

    /// <summary>
    ///     Parses the digits of a hexadecimal color, the text after the <c>#</c>.
    /// </summary>
    /// <param name="digits">The digits: 3, 4, 6 or 8 of them, in any letter case, in CSS order (the alpha pair, when present, comes last).</param>
    /// <param name="color">The color when the digits are valid (alpha 255 when the form has none); otherwise the default value.</param>
    /// <returns><see langword="true"/> when the digits are valid.</returns>
    public static bool TryParseHex(ReadOnlySpan<char> digits, out Rgba32 color)
    {
        color = default;
        if (digits.Length is not (3 or 4 or 6 or 8))
        {
            return false;
        }

        Span<int> values = stackalloc int[4];
        values[3] = 255;
        var isShort = digits.Length <= 4;
        var channels = digits.Length / (isShort ? 1 : 2);
        for (var i = 0; i < channels; i++)
        {
            if (isShort)
            {
                if (!char.IsAsciiHexDigit(digits[i]))
                {
                    return false;
                }

                var digit = HexValue(digits[i]);
                values[i] = (digit * 16) + digit;
            }
            else
            {
                if (!char.IsAsciiHexDigit(digits[2 * i]) || !char.IsAsciiHexDigit(digits[(2 * i) + 1]))
                {
                    return false;
                }

                values[i] = (HexValue(digits[2 * i]) * 16) + HexValue(digits[(2 * i) + 1]);
            }
        }

        color = new Rgba32((byte)values[0], (byte)values[1], (byte)values[2], (byte)values[3]);
        return true;
    }

    /// <summary>
    ///     Looks up a CSS named color.
    /// </summary>
    /// <param name="name">The name, in any letter case, without surrounding white space.</param>
    /// <param name="color">The color when the name is known; otherwise the default value.</param>
    /// <returns><see langword="true"/> for one of the 148 CSS color names or <c>transparent</c>; otherwise <see langword="false"/>.</returns>
    public static bool TryGetNamedColor(string? name, out Rgba32 color)
    {
        if (name is not null && Named.TryGetValue(name, out color))
        {
            return true;
        }

        color = default;
        return false;
    }

    /// <summary>
    ///     Formats a color as a lower-case hexadecimal CSS color: <c>#rrggbb</c>, or <c>#rrggbbaa</c> when it is not opaque.
    /// </summary>
    /// <param name="color">The color.</param>
    /// <returns>The CSS text, which <see cref="TryParse"/> reads back to the same color.</returns>
    public static string ToCss(Rgba32 color) =>
        color.A == 255
            ? string.Create(CultureInfo.InvariantCulture, $"#{color.R:x2}{color.G:x2}{color.B:x2}")
            : string.Create(CultureInfo.InvariantCulture, $"#{color.R:x2}{color.G:x2}{color.B:x2}{color.A:x2}");

    /// <summary>
    ///     Gets the value of one hexadecimal digit.
    /// </summary>
    /// <param name="digit">The digit, already checked with <see cref="char.IsAsciiHexDigit"/>.</param>
    /// <returns>The value, 0 to 15.</returns>
    private static int HexValue(char digit) => digit <= '9' ? digit - '0' : (digit | 0x20) - 'a' + 10;

    /// <summary>
    ///     Builds the table of named colors.
    /// </summary>
    /// <returns>The table, with <c>transparent</c> added.</returns>
    private static FrozenDictionary<string, Rgba32> BuildNamedColors()
    {
        var table = new Dictionary<string, Rgba32>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, value) in NamedColors)
        {
            table[name] = new Rgba32((byte)(value >> 16), (byte)(value >> 8), (byte)value, 255);
        }

        table["transparent"] = new Rgba32(0, 0, 0, 0);
        return table.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     Splits the arguments of a color function into channel tokens and an optional alpha token, in one of the two
    ///     CSS syntaxes: the legacy one (three or four comma-separated components, no slash) or the modern one (three
    ///     space-separated components, optionally followed by a slash and one alpha). Mixed separators, empty
    ///     components, and trailing commas are rejected.
    /// </summary>
    /// <param name="arguments">The text between the parentheses.</param>
    /// <param name="channels">The three channel tokens.</param>
    /// <param name="alpha">The alpha token, or null when the color has none.</param>
    /// <param name="legacy"><see langword="true"/> for the comma syntax; <see langword="false"/> for the space syntax.</param>
    /// <returns><see langword="true"/> when the arguments follow one of the two syntaxes.</returns>
    private static bool TrySplitArguments(string arguments, out string[] channels, out string? alpha, out bool legacy)
    {
        channels = [];
        alpha = null;
        legacy = arguments.Contains(',', StringComparison.Ordinal);
        if (legacy)
        {
            var parts = arguments.Split(',');
            if (parts.Length is not (3 or 4) || arguments.Contains('/', StringComparison.Ordinal))
            {
                return false;
            }

            for (var i = 0; i < parts.Length; i++)
            {
                parts[i] = parts[i].Trim();
                if (parts[i].Length == 0 || parts[i].Any(char.IsWhiteSpace))
                {
                    return false;
                }
            }

            channels = [parts[0], parts[1], parts[2]];
            alpha = parts.Length == 4 ? parts[3] : null;
            return true;
        }

        var slashParts = arguments.Split('/');
        if (slashParts.Length > 2)
        {
            return false;
        }

        var components = slashParts[0].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (components.Length != 3)
        {
            return false;
        }

        if (slashParts.Length == 2)
        {
            var alphaTokens = slashParts[1].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (alphaTokens.Length != 1)
            {
                return false;
            }

            alpha = alphaTokens[0];
        }

        channels = components;
        return true;
    }

    /// <summary>
    ///     Parses the arguments of <c>rgb()</c> or <c>rgba()</c>.
    /// </summary>
    /// <param name="arguments">The text between the parentheses.</param>
    /// <param name="color">The color.</param>
    /// <returns><see langword="true"/> when the arguments are valid.</returns>
    private static bool TryParseRgb(string arguments, out Rgba32 color)
    {
        color = default;
        if (!TrySplitArguments(arguments, out var channels, out var alphaText, out var legacy))
        {
            return false;
        }

        Span<byte> bytes = stackalloc byte[3];
        for (var i = 0; i < 3; i++)
        {
            if (!TryParseNumberOrPercent(channels[i], 255, !legacy, out var value))
            {
                return false;
            }

            bytes[i] = ToByte(Math.Clamp(value, 0, 255));
        }

        if (!TryParseAlpha(alphaText, !legacy, out var alpha))
        {
            return false;
        }

        color = new Rgba32(bytes[0], bytes[1], bytes[2], alpha);
        return true;
    }

    /// <summary>
    ///     Parses the arguments of <c>hsl()</c> or <c>hsla()</c>.
    /// </summary>
    /// <param name="arguments">The text between the parentheses.</param>
    /// <param name="color">The color.</param>
    /// <returns><see langword="true"/> when the arguments are valid.</returns>
    private static bool TryParseHsl(string arguments, out Rgba32 color)
    {
        color = default;

        // The legacy comma syntax requires percentages for saturation and lightness; the space syntax also takes numbers
        if (!TrySplitArguments(arguments, out var channels, out var alphaText, out var legacy)
            || (legacy && !(channels[1].EndsWith('%') && channels[2].EndsWith('%')))
            || !TryParseHue(channels[0], out var hue)
            || !TryParseNumberOrPercent(channels[1], 100, !legacy, out var saturation)
            || !TryParseNumberOrPercent(channels[2], 100, !legacy, out var lightness)
            || !TryParseAlpha(alphaText, !legacy, out var alpha))
        {
            return false;
        }

        // The conversion runs as browsers run it (Blink's HSLToSRGB): in double precision, each channel stored in single
        // precision and scaled to 255 in single precision before it is rounded, so a channel that falls just below a
        // half rounds as in a browser
        var s = Math.Clamp(saturation, 0, 100) / 100;
        var l = Math.Clamp(lightness, 0, 100) / 100;
        var h = ((hue % 360) + 360) % 360;
        var a = s * Math.Min(l, 1 - l);
        byte Channel(int n)
        {
            var k = (n + (h / 30)) % 12;
            var channel = (float)(l - (a * Math.Max(-1, Math.Min(Math.Min(k - 3, 9 - k), 1))));
            return ToByte(channel * 255f);
        }

        color = new Rgba32(Channel(0), Channel(8), Channel(4), alpha);
        return true;
    }

    /// <summary>
    ///     Parses a hue: a number of degrees or a number with a <c>deg</c>, <c>grad</c>, <c>rad</c> or <c>turn</c> unit.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <param name="degrees">The hue in degrees.</param>
    /// <returns><see langword="true"/> when the token is a hue whose value in degrees is finite.</returns>
    private static bool TryParseHue(string token, out double degrees)
    {
        var lower = token.ToLowerInvariant();
        var factor = 1.0;
        var number = lower;
        foreach (var (unit, unitFactor) in new[] { ("deg", 1.0), ("grad", 0.9), ("rad", 180 / Math.PI), ("turn", 360.0) })
        {
            if (lower.EndsWith(unit, StringComparison.Ordinal))
            {
                number = lower[..^unit.Length];
                factor = unitFactor;
                break;
            }
        }

        // The converted value can overflow even when the number itself is finite (1e308turn)
        if (TryParseNumber(number, out var value) && double.IsFinite(value * factor))
        {
            degrees = value * factor;
            return true;
        }

        degrees = 0;
        return false;
    }

    /// <summary>
    ///     Parses an alpha value: absent (opaque), a number from 0 to 1 or a percentage.
    /// </summary>
    /// <param name="token">The token, or null.</param>
    /// <param name="allowNone">Whether the keyword <c>none</c> is accepted (the space syntax).</param>
    /// <param name="alpha">The alpha as a byte.</param>
    /// <returns><see langword="true"/> when the token is absent or valid.</returns>
    private static bool TryParseAlpha(string? token, bool allowNone, out byte alpha)
    {
        alpha = 255;
        if (token is null)
        {
            return true;
        }

        if (!TryParseNumberOrPercent(token, 1, allowNone, out var value))
        {
            return false;
        }

        alpha = ToByte(Math.Clamp(value, 0, 1) * 255);
        return true;
    }

    /// <summary>
    ///     Parses a number, or a percentage that is scaled to a reference value (100% is <paramref name="full"/>).
    /// </summary>
    /// <param name="token">The token.</param>
    /// <param name="full">The value that 100% stands for.</param>
    /// <param name="allowNone">Whether the keyword <c>none</c>, which counts as zero, is accepted (the space syntax).</param>
    /// <param name="value">The value.</param>
    /// <returns><see langword="true"/> when the token is valid.</returns>
    private static bool TryParseNumberOrPercent(string token, double full, bool allowNone, out double value)
    {
        if (token.EndsWith('%'))
        {
            if (TryParseNumber(token[..^1], out var percent))
            {
                value = percent / 100 * full;
                return true;
            }

            value = 0;
            return false;
        }

        if (allowNone && string.Equals(token, "none", StringComparison.OrdinalIgnoreCase))
        {
            value = 0;
            return true;
        }

        return TryParseNumber(token, out value);
    }

    /// <summary>
    ///     Parses a finite number in the invariant culture, without thousands separators or exponent signs beyond what
    ///     <see cref="NumberStyles.Float"/> allows.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <param name="value">The value.</param>
    /// <returns><see langword="true"/> when the token is a finite number.</returns>
    private static bool TryParseNumber(string token, out double value) =>
        double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);

    /// <summary>
    ///     Rounds a channel value half away from zero into a byte.
    /// </summary>
    /// <param name="value">The value, from 0 to 255.</param>
    /// <returns>The byte.</returns>
    private static byte ToByte(double value) => (byte)Math.Clamp(Math.Round(value, MidpointRounding.AwayFromZero), 0, 255);
}
