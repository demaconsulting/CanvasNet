using System.Globalization;
using System.Numerics;
using System.Text;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Geometry;
using DemaConsulting.CanvasNet.Svg.Model;
using Path = DemaConsulting.CanvasNet.Geometry.Path;

namespace DemaConsulting.CanvasNet.Svg.Serialization;

/// <summary>
///     Formats model values as SVG and CSS text: the inverse of <see cref="SvgValueParser"/>, deterministic and
///     culture independent.
/// </summary>
/// <remarks>
///     Numbers are written as the shortest text that reads back to the same <see cref="float"/> (<c>R</c>
///     format, invariant culture), with <c>-0</c> written as <c>0</c>. A non-finite number cannot be expressed
///     in SVG, so formatting one throws <see cref="InvalidOperationException"/>. The class is stateless and
///     thread-safe.
/// </remarks>
internal static class SvgValueFormatter
{
    /// <summary>Formats a number.</summary>
    /// <param name="value">The finite number.</param>
    /// <returns>The shortest round-trip text, with no sign on zero.</returns>
    /// <exception cref="InvalidOperationException">Thrown when <paramref name="value"/> is NaN or infinite.</exception>
    public static string Number(float value)
    {
        if (!float.IsFinite(value))
        {
            throw new InvalidOperationException("The document contains a non-finite number and cannot be written as SVG.");
        }

        return value.CompareTo(0f) == 0 ? "0" : value.ToString("R", CultureInfo.InvariantCulture);
    }

    /// <summary>Formats a length.</summary>
    /// <param name="length">The length.</param>
    /// <returns>The expression text, or the number followed by its unit.</returns>
    public static string Length(SvgLength length) =>
        length.Expression ?? Number(length.Value) + SvgKeywords.Unit.ToText(length.Unit);

    /// <summary>Formats a list of lengths separated by spaces.</summary>
    /// <param name="lengths">The lengths.</param>
    /// <returns>The list text.</returns>
    public static string Lengths(EquatableArray<SvgLength> lengths) => string.Join(' ', lengths.Select(Length));

    /// <summary>Formats a list of numbers separated by spaces.</summary>
    /// <param name="numbers">The numbers.</param>
    /// <returns>The list text.</returns>
    public static string Numbers(EquatableArray<float> numbers) => string.Join(' ', numbers.Select(Number));

    /// <summary>Formats a <c>points</c> list.</summary>
    /// <param name="points">The points.</param>
    /// <returns>The list text as <c>x,y x,y</c>.</returns>
    public static string Points(EquatableArray<Vector2> points) =>
        string.Join(' ', points.Select(p => Number(p.X) + "," + Number(p.Y)));

    /// <summary>Formats a <c>viewBox</c>.</summary>
    /// <param name="viewBox">The view box.</param>
    /// <returns>The four numbers.</returns>
    public static string ViewBox(SvgViewBox viewBox) =>
        string.Join(' ', Number(viewBox.X), Number(viewBox.Y), Number(viewBox.Width), Number(viewBox.Height));

    /// <summary>Formats a <c>preserveAspectRatio</c>.</summary>
    /// <param name="ratio">The value.</param>
    /// <returns>The alignment, followed by <c>slice</c> when slicing.</returns>
    public static string AspectRatio(SvgAspectRatio ratio) =>
        SvgKeywords.Align.ToText(ratio.Align) + (ratio.Slice ? " slice" : string.Empty);

    /// <summary>Formats a composed transform in the shortest faithful form.</summary>
    /// <param name="m">The matrix.</param>
    /// <returns><c>translate()</c>, <c>scale()</c>, or <c>matrix()</c>.</returns>
    public static string Transform(Matrix3x2 m)
    {
        var noShear = IsZero(m.M12) && IsZero(m.M21);
        if (noShear && IsOne(m.M11) && IsOne(m.M22) && !(IsZero(m.M31) && IsZero(m.M32)))
        {
            return $"translate({Number(m.M31)} {Number(m.M32)})";
        }

        if (noShear && IsZero(m.M31) && IsZero(m.M32) && !(IsOne(m.M11) && IsOne(m.M22)))
        {
            return $"scale({Number(m.M11)} {Number(m.M22)})";
        }

        return string.Join(' ', "matrix(" + Number(m.M11), Number(m.M12), Number(m.M21), Number(m.M22), Number(m.M31), Number(m.M32) + ")");
    }

    /// <summary>Formats a color.</summary>
    /// <param name="color">The color.</param>
    /// <returns>The CSS text of the core color formatter.</returns>
    public static string Color(Rgba32 color) => CssColor.ToCss(color);

    /// <summary>Formats a paint.</summary>
    /// <param name="paint">The paint.</param>
    /// <returns><c>none</c>, a color, or <c>url(#id)</c> with an optional fallback.</returns>
    public static string Paint(SvgPaint paint) =>
        paint switch
        {
            SvgPaintColor c => Color(c.Color),
            SvgPaintCurrentColor => "currentColor",
            SvgPaintReference r => (r.ExternalUrl is { } url ? "url(" + url + ")" : "url(#" + r.Server.Id + ")") +
                                   (r.Fallback is null ? string.Empty : " " + Paint(r.Fallback)),
            _ => "none",
        };

    /// <summary>
    ///     Formats a font family list: generic keywords and plain identifiers unquoted, every other name in single
    ///     quotes with backslashes, quotes, and control characters escaped, so that
    ///     <see cref="SvgValueParser.TryParseFontFamily(string, out string[])"/> reads the same names back.
    /// </summary>
    /// <param name="families">The family names.</param>
    /// <returns>The comma-separated list.</returns>
    public static string FontFamily(EquatableArray<string> families) =>
        string.Join(", ", families.Select(QuoteFamily));

    /// <summary>The generic family keywords, which are written without quotes.</summary>
    private static readonly HashSet<string> GenericFamilies = new(StringComparer.OrdinalIgnoreCase)
    {
        "serif", "sans-serif", "monospace", "cursive", "fantasy", "system-ui", "ui-serif", "ui-sans-serif",
        "ui-monospace", "ui-rounded", "math", "emoji", "fangsong",
    };

    /// <summary>Formats one family name.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The name as a keyword, an identifier, or an escaped quoted string.</returns>
    private static string QuoteFamily(string name)
    {
        // A generic keyword, or an identifier that is not a reserved CSS word, needs no quotes
        var plain = name.Length > 0 &&
                    (char.IsAsciiLetter(name[0]) || name[0] == '_' || name[0] > 0x7F) &&
                    name.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' || c > 0x7F) &&
                    name is not ("inherit" or "initial" or "unset" or "default");
        if (plain || GenericFamilies.Contains(name))
        {
            return name;
        }

        var builder = new StringBuilder("'");
        foreach (var c in name)
        {
            if (c is '\\' or '\'')
            {
                builder.Append('\\').Append(c);
            }
            else if (c < ' ' || c == '\u007F')
            {
                builder.Append('\\').Append(((int)c).ToString("x", CultureInfo.InvariantCulture)).Append(' ');
            }
            else
            {
                builder.Append(c);
            }
        }

        return builder.Append('\'').ToString();
    }

    /// <summary>Formats a font weight.</summary>
    /// <param name="weight">The weight.</param>
    /// <returns>The number, <c>bolder</c>, or <c>lighter</c>.</returns>
    public static string FontWeight(SvgFontWeight weight) =>
        weight.Kind switch
        {
            SvgFontWeightKind.Bolder => "bolder",
            SvgFontWeightKind.Lighter => "lighter",
            _ => Number(weight.Value),
        };

    /// <summary>Formats an <c>orient</c>.</summary>
    /// <param name="orient">The orientation.</param>
    /// <returns><c>auto</c>, <c>auto-start-reverse</c>, or the angle.</returns>
    public static string Orient(SvgOrient orient) =>
        orient.Kind switch
        {
            SvgOrientKind.Auto => "auto",
            SvgOrientKind.AutoStartReverse => "auto-start-reverse",
            _ => orient.HasUnit ? Number(orient.Degrees) + "deg" : Number(orient.Degrees),
        };

    /// <summary>Formats path data from core geometry.</summary>
    /// <param name="path">The geometry.</param>
    /// <returns>Absolute <c>M</c>, <c>L</c>, <c>Q</c>, <c>C</c>, <c>A</c>, and <c>Z</c> commands.</returns>
    public static string PathData(Path path)
    {
        var builder = new StringBuilder();
        foreach (var subpath in path.Subpaths)
        {
            Append(builder, "M", subpath.Start);
            foreach (var command in subpath.Commands)
            {
                builder.Append(' ');
                switch (command.Type)
                {
                    case PathCommandType.LineTo:
                        Append(builder, "L", command.EndPoint);
                        break;
                    case PathCommandType.QuadraticBezierTo:
                        Append(builder, "Q", command.Control1);
                        builder.Append(' ');
                        Append(builder, string.Empty, command.EndPoint);
                        break;
                    case PathCommandType.CubicBezierTo:
                        Append(builder, "C", command.Control1);
                        builder.Append(' ');
                        Append(builder, string.Empty, command.Control2);
                        builder.Append(' ');
                        Append(builder, string.Empty, command.EndPoint);
                        break;
                    case PathCommandType.ArcTo:
                        Append(builder, "A", command.Radius);
                        builder.Append(' ').Append(Number(command.RotationDegrees)).Append(' ')
                            .Append(command.LargeArc ? '1' : '0').Append(' ').Append(command.Sweep ? '1' : '0').Append(' ');
                        Append(builder, string.Empty, command.EndPoint);
                        break;
                    default:
                        builder.Append('Z');
                        break;
                }
            }

            builder.Append(' ');
        }

        return builder.ToString().Trim();
    }

    /// <summary>Appends a command letter and a point.</summary>
    /// <param name="builder">The text so far.</param>
    /// <param name="letter">The command letter, possibly empty.</param>
    /// <param name="point">The point.</param>
    private static void Append(StringBuilder builder, string letter, Vector2 point) =>
        builder.Append(letter).Append(Number(point.X)).Append(' ').Append(Number(point.Y));

    /// <summary>Tells whether a number is zero, treating negative zero as zero.</summary>
    /// <param name="value">The number.</param>
    /// <returns><see langword="true"/> for 0 and -0.</returns>
    private static bool IsZero(float value) => value.CompareTo(0f) == 0;

    /// <summary>Tells whether a number is exactly one.</summary>
    /// <param name="value">The number.</param>
    /// <returns><see langword="true"/> for 1.</returns>
    private static bool IsOne(float value) => value.CompareTo(1f) == 0;
}
