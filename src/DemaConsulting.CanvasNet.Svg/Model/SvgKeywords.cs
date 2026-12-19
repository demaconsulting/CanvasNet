using System.Runtime.CompilerServices;

namespace DemaConsulting.CanvasNet.Svg.Model;

/// <summary>
///     The SVG and CSS keyword tables of the model's enumerations, shared by the reader and the writer so the
///     two directions can never disagree on a spelling.
/// </summary>
/// <remarks>
///     A table maps each enumeration value (by its integer value, in declaration order) to its keyword. Parsing
///     is case-insensitive, as the CSS keywords are; writing always produces the canonical spelling. The class
///     is stateless apart from the immutable tables and is thread-safe.
/// </remarks>
internal static class SvgKeywords
{
    /// <summary>The <c>fill-rule</c> and <c>clip-rule</c> keywords.</summary>
    public static readonly Table<SvgFillRule> FillRule = new("nonzero", "evenodd");

    /// <summary>The <c>stroke-linecap</c> keywords.</summary>
    public static readonly Table<SvgLineCap> LineCap = new("butt", "round", "square");

    /// <summary>The <c>stroke-linejoin</c> keywords.</summary>
    public static readonly Table<SvgLineJoin> LineJoin = new("miter", "round", "bevel", "miter-clip", "arcs");

    /// <summary>The <c>text-anchor</c> keywords.</summary>
    public static readonly Table<SvgTextAnchor> TextAnchor = new("start", "middle", "end");

    /// <summary>The <c>font-style</c> keywords.</summary>
    public static readonly Table<SvgFontSlant> FontSlant = new("normal", "italic", "oblique");

    /// <summary>The <c>font-size</c> keywords.</summary>
    public static readonly Table<SvgFontSizeKeyword> FontSizeKeyword = new(
        "xx-small", "x-small", "small", "medium", "large", "x-large", "xx-large", "xxx-large", "larger", "smaller");

    /// <summary>The <c>baseline-shift</c> keywords.</summary>
    public static readonly Table<SvgBaselineShiftKeyword> BaselineShiftKeyword = new("baseline", "sub", "super");

    /// <summary>The <c>overflow</c> keywords.</summary>
    public static readonly Table<SvgOverflow> Overflow = new("visible", "hidden", "scroll", "auto");

    /// <summary>The <c>image-rendering</c> keywords.</summary>
    public static readonly Table<SvgImageRendering> ImageRendering =
        new("auto", "optimizeSpeed", "optimizeQuality", "crisp-edges", "pixelated", "smooth", "high-quality");

    /// <summary>The <c>visibility</c> keywords.</summary>
    public static readonly Table<SvgVisibility> Visibility = new("visible", "hidden", "collapse");

    /// <summary>
    ///     The canonical <c>paint-order</c> spellings, the writer's text: the reader parses the keyword list itself, as the
    ///     value is a list and any prefix of an order stands for one of the six.
    /// </summary>
    public static readonly Table<SvgPaintOrder> PaintOrder = new(
        "normal", "fill markers stroke", "stroke fill markers", "stroke markers fill", "markers fill stroke", "markers stroke fill");

    /// <summary>The <c>spreadMethod</c> keywords.</summary>
    public static readonly Table<SvgSpread> Spread = new("pad", "reflect", "repeat");

    /// <summary>The <c>*Units</c> keywords.</summary>
    public static readonly Table<SvgUnits> Units = new("userSpaceOnUse", "objectBoundingBox");

    /// <summary>The <c>markerUnits</c> keywords.</summary>
    public static readonly Table<SvgMarkerUnits> MarkerUnits = new("strokeWidth", "userSpaceOnUse");

    /// <summary>The <c>xml:space</c> keywords.</summary>
    public static readonly Table<SvgXmlSpace> XmlSpace = new("default", "preserve");

    /// <summary>The <c>preserveAspectRatio</c> alignment keywords.</summary>
    public static readonly Table<SvgAlign> Align = new(
        "none", "xMinYMin", "xMidYMin", "xMaxYMin", "xMinYMid", "xMidYMid", "xMaxYMid", "xMinYMax", "xMidYMax",
        "xMaxYMax");

    /// <summary>The length unit suffixes; the empty first entry is the unit-less number.</summary>
    public static readonly Table<SvgUnit> Unit = new(
        string.Empty, "px", "pt", "pc", "in", "cm", "mm", "Q", "em", "ex", "ch", "rem", "lh", "rlh", "vw", "vh",
        "vmin", "vmax", "%");

    /// <summary>The <c>feComposite</c> operator keywords.</summary>
    public static readonly Table<SvgCompositeOperator> CompositeOperator =
        new("over", "in", "out", "atop", "xor", "arithmetic");

    /// <summary>The <c>feBlend</c> mode keywords.</summary>
    public static readonly Table<SvgBlendMode> BlendMode = new(
        "normal", "multiply", "screen", "darken", "lighten", "overlay", "color-dodge", "color-burn", "hard-light",
        "soft-light", "difference", "exclusion", "hue", "saturation", "color", "luminosity");

    /// <summary>The <c>feColorMatrix</c> type keywords.</summary>
    public static readonly Table<SvgColorMatrixType> ColorMatrixType =
        new("matrix", "saturate", "hueRotate", "luminanceToAlpha");

    /// <summary>The transfer function type keywords.</summary>
    public static readonly Table<SvgFuncType> FuncType = new("identity", "table", "discrete", "linear", "gamma");

    /// <summary>The channel selector keywords.</summary>
    public static readonly Table<SvgChannel> Channel = new("R", "G", "B", "A");

    /// <summary>The <c>feMorphology</c> operator keywords.</summary>
    public static readonly Table<SvgMorphologyOperator> MorphologyOperator = new("erode", "dilate");

    /// <summary>The <c>edgeMode</c> keywords.</summary>
    public static readonly Table<SvgEdgeMode> EdgeMode = new("duplicate", "wrap", "none");

    /// <summary>The <c>feTurbulence</c> type keywords.</summary>
    public static readonly Table<SvgTurbulenceType> TurbulenceType = new("turbulence", "fractalNoise");

    /// <summary>A keyword table for one enumeration whose underlying type is <see cref="int"/>.</summary>
    /// <typeparam name="T">The enumeration; its values must be 0, 1, 2, and so on, matching the keywords.</typeparam>
    internal sealed class Table<T>
        where T : unmanaged, Enum
    {
        /// <summary>The canonical keyword of each value, indexed by the value.</summary>
        private readonly string[] _keywords;

        /// <summary>The values by case-insensitive keyword.</summary>
        private readonly Dictionary<string, int> _lookup;

        /// <summary>Initializes a table over <paramref name="keywords"/>.</summary>
        /// <param name="keywords">The keywords in the order of the enumeration's values.</param>
        public Table(params string[] keywords)
        {
            _keywords = keywords;
            _lookup = new Dictionary<string, int>(keywords.Length, StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < keywords.Length; i++)
            {
                _lookup.TryAdd(keywords[i], i);
            }
        }

        /// <summary>Looks a keyword up.</summary>
        /// <param name="text">The keyword text, already trimmed.</param>
        /// <param name="value">The value when the keyword is known.</param>
        /// <returns><see langword="true"/> when <paramref name="text"/> is a keyword of this table.</returns>
        public bool TryParse(string text, out T value)
        {
            if (text.Length > 0 && _lookup.TryGetValue(text, out var index))
            {
                value = Unsafe.As<int, T>(ref index);
                return true;
            }

            value = default;
            return false;
        }

        /// <summary>Gets the canonical keyword of <paramref name="value"/>.</summary>
        /// <param name="value">The value.</param>
        /// <returns>The keyword.</returns>
        public string ToText(T value)
        {
            var index = Unsafe.As<T, int>(ref value);
            return _keywords[index];
        }
    }
}
