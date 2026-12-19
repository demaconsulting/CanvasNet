using DemaConsulting.CanvasNet.Canvas;

namespace DemaConsulting.CanvasNet.Svg.Model;

/// <summary>How an <see cref="SvgValue{T}"/> was specified.</summary>
/// <remarks>New members may be added in a later version, so a <c>switch</c> over it needs a default case.</remarks>
public enum SvgValueKind
{
    /// <summary>Nothing was specified; the property inherits or takes its initial value as it defines.</summary>
    Unspecified,

    /// <summary>The CSS-wide keyword <c>inherit</c>.</summary>
    Inherit,

    /// <summary>
    ///     The CSS-wide keyword <c>initial</c>, which also stands for the property's own initial keyword
    ///     (<c>none</c> for <c>clip-path</c> and <c>filter</c>, <c>normal</c> for <c>line-height</c>).
    /// </summary>
    Initial,

    /// <summary>An explicit value in <see cref="SvgValue{T}.Value"/>.</summary>
    Value,

    /// <summary>
    ///     The keyword <c>currentColor</c> (CSS Color 4), for the color-valued properties other than <c>fill</c> and
    ///     <c>stroke</c>: it stands for the <c>color</c> of the element the property is used on, so it is resolved by the
    ///     renderer, not by the reader.
    /// </summary>
    CurrentColor,
}

/// <summary>A specified (not computed) property value: unspecified, a CSS-wide keyword, or a value.</summary>
/// <typeparam name="T">The value type.</typeparam>
/// <param name="Kind">How the property was specified.</param>
/// <param name="Value">The value when <paramref name="Kind"/> is <see cref="SvgValueKind.Value"/>.</param>
public readonly record struct SvgValue<T>(SvgValueKind Kind, T? Value)
{
    /// <summary>Gets a value indicating whether anything was specified.</summary>
    public bool IsSpecified => Kind != SvgValueKind.Unspecified;

    /// <summary>Creates an explicit value.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The specified value.</returns>
    public static SvgValue<T> Of(T value) => new(SvgValueKind.Value, value);

    /// <summary>Gets the <c>inherit</c> keyword.</summary>
    public static SvgValue<T> Inherit => new(SvgValueKind.Inherit, default);

    /// <summary>Gets the <c>initial</c> keyword.</summary>
    public static SvgValue<T> Initial => new(SvgValueKind.Initial, default);

    /// <summary>Gets the <c>currentColor</c> keyword.</summary>
    public static SvgValue<T> CurrentColor => new(SvgValueKind.CurrentColor, default);

    /// <summary>Converts a value to the explicit specified value, so a property can be set with the value itself.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The specified value.</returns>
    public static implicit operator SvgValue<T>(T value) => Of(value);
}

/// <summary>A <c>fill</c> or <c>stroke</c> paint.</summary>
public abstract record SvgPaint
{
    /// <summary>Prevents derivation outside the model, keeping the hierarchy closed.</summary>
    private protected SvgPaint()
    {
    }

    /// <summary>Gets the <c>none</c> paint.</summary>
    public static SvgPaint None => SvgPaintNone.Instance;

    /// <summary>Gets the <c>currentColor</c> paint.</summary>
    public static SvgPaint CurrentColor => SvgPaintCurrentColor.Instance;

    /// <summary>Creates a solid color paint.</summary>
    /// <param name="color">The color, with alpha.</param>
    /// <returns>The paint.</returns>
    public static SvgPaint FromColor(Rgba32 color) => new SvgPaintColor(color);

    /// <summary>Creates a paint that refers to a gradient or pattern of the document.</summary>
    /// <param name="id">The <c>id</c> of the paint server, without <c>#</c>.</param>
    /// <param name="fallback">The paint used when the reference does not resolve, or <see langword="null"/>.</param>
    /// <returns>The paint.</returns>
    public static SvgPaint FromServer(string id, SvgPaint? fallback = null) =>
        new SvgPaintReference(new SvgRef<SvgPaintServer>(id), fallback);

    /// <summary>Parses a CSS paint.</summary>
    /// <param name="css">
    ///     The text: <c>none</c>, <c>currentColor</c>, a color (<c>#rrggbb</c>, <c>rgb()</c>, a name), or a <c>url(#id)</c> with
    ///     an optional fallback.
    /// </param>
    /// <returns>The paint.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="css"/> is null.</exception>
    /// <exception cref="FormatException">Thrown when the text is not a valid paint.</exception>
    public static SvgPaint Parse(string css)
    {
        ArgumentNullException.ThrowIfNull(css);
        return TryParse(css, out var paint) ? paint : throw new FormatException($"'{css}' is not a valid SVG paint.");
    }

    /// <summary>Parses a CSS paint, as <see cref="Parse"/> does, without throwing.</summary>
    /// <param name="css">The text, or <see langword="null"/>.</param>
    /// <param name="paint">The paint; <see cref="None"/> when the text is not valid.</param>
    /// <returns><see langword="true"/> when the text is a valid paint.</returns>
    public static bool TryParse(string? css, out SvgPaint paint)
    {
        if (css is null)
        {
            paint = None;
            return false;
        }

        return Serialization.SvgValueParser.TryParsePaint(css, out paint);
    }
}

/// <summary>The <c>none</c> paint.</summary>
public sealed record SvgPaintNone : SvgPaint
{
    /// <summary>Gets the shared instance.</summary>
    public static SvgPaintNone Instance { get; } = new();
}

/// <summary>The <c>currentColor</c> paint: the <c>color</c> of the element that is painted (CSS Color 4).</summary>
public sealed record SvgPaintCurrentColor : SvgPaint
{
    /// <summary>Gets the shared instance.</summary>
    public static SvgPaintCurrentColor Instance { get; } = new();
}

/// <summary>A solid color paint.</summary>
/// <param name="Color">The color, with alpha.</param>
public sealed record SvgPaintColor(Rgba32 Color) : SvgPaint;

/// <summary>A reference to a paint server (gradient or pattern) with an optional fallback.</summary>
/// <param name="Server">The referenced paint server; empty for a reference to another document.</param>
/// <param name="Fallback">The fallback used when the reference does not resolve, or <see langword="null"/>.</param>
/// <param name="ExternalUrl">
///     The text of a <c>url()</c> that names another document, which is never loaded: the reference does not resolve, so
///     the fallback is used (SVG 2, Painting: an invalid reference uses the fallback). <see langword="null"/> for a
///     reference to an element of this document.
/// </param>
public sealed record SvgPaintReference(SvgRef<SvgPaintServer> Server, SvgPaint? Fallback, string? ExternalUrl = null) : SvgPaint;

/// <summary>The rule that decides which areas are inside a shape.</summary>
/// <remarks>New members may be added in a later version, so a <c>switch</c> over it needs a default case.</remarks>
public enum SvgFillRule
{
    /// <summary><c>nonzero</c>.</summary>
    NonZero,

    /// <summary><c>evenodd</c>.</summary>
    EvenOdd,
}

/// <summary>The shape at the end of an open stroke.</summary>
/// <remarks>New members may be added in a later version, so a <c>switch</c> over it needs a default case.</remarks>
public enum SvgLineCap
{
    /// <summary><c>butt</c>.</summary>
    Butt,

    /// <summary><c>round</c>.</summary>
    Round,

    /// <summary><c>square</c>.</summary>
    Square,
}

/// <summary>The shape at a stroke corner.</summary>
/// <remarks>The keyword set follows SVG 2 and CSS, which may grow: new members may be added, so a <c>switch</c> over it needs a default case.</remarks>
public enum SvgLineJoin
{
    /// <summary><c>miter</c>.</summary>
    Miter,

    /// <summary><c>round</c>.</summary>
    Round,

    /// <summary><c>bevel</c>.</summary>
    Bevel,

    /// <summary><c>miter-clip</c>.</summary>
    MiterClip,

    /// <summary><c>arcs</c>.</summary>
    Arcs,
}

/// <summary>How text is anchored to its x position.</summary>
/// <remarks>New members may be added in a later version, so a <c>switch</c> over it needs a default case.</remarks>
public enum SvgTextAnchor
{
    /// <summary><c>start</c>.</summary>
    Start,

    /// <summary><c>middle</c>.</summary>
    Middle,

    /// <summary><c>end</c>.</summary>
    End,
}

/// <summary>A <c>font-style</c> value; named to avoid the public <c>SvgFontStyle</c> of the codec.</summary>
/// <remarks>New members may be added in a later version, so a <c>switch</c> over it needs a default case.</remarks>
public enum SvgFontSlant
{
    /// <summary><c>normal</c>.</summary>
    Normal,

    /// <summary><c>italic</c>.</summary>
    Italic,

    /// <summary><c>oblique</c>.</summary>
    Oblique,
}

/// <summary>An <c>overflow</c> value.</summary>
/// <remarks>New members may be added in a later version, so a <c>switch</c> over it needs a default case.</remarks>
public enum SvgOverflow
{
    /// <summary><c>visible</c>.</summary>
    Visible,

    /// <summary><c>hidden</c>.</summary>
    Hidden,

    /// <summary><c>scroll</c>.</summary>
    Scroll,

    /// <summary><c>auto</c>.</summary>
    Auto,
}

/// <summary>A <c>display</c> value, reduced to what decides whether an element is rendered.</summary>
/// <remarks>New members may be added if more values of the property become distinguishable, so a <c>switch</c> over it needs a default case.</remarks>
public enum SvgDisplay
{
    /// <summary>Any value other than <c>none</c> and <c>contents</c>: the element is rendered.</summary>
    Inline,

    /// <summary>
    ///     <c>contents</c>: the element makes no box of its own; a container is replaced by its contents, and any other
    ///     element is not rendered (CSS Display 3, Appendix B).
    /// </summary>
    Contents,

    /// <summary><c>none</c>: the element and its descendants are not rendered.</summary>
    None,
}

/// <summary>A <c>visibility</c> value (CSS 2.1, 11.2).</summary>
/// <remarks>New members may be added in a later version, so a <c>switch</c> over it needs a default case.</remarks>
public enum SvgVisibility
{
    /// <summary><c>visible</c>: the element is painted.</summary>
    Visible,

    /// <summary><c>hidden</c>: the element is not painted but still takes its place in the layout and the bounding boxes.</summary>
    Hidden,

    /// <summary><c>collapse</c>: as <c>hidden</c> for every SVG element (CSS 2.1 limits the difference to table parts).</summary>
    Collapse,
}

/// <summary>
///     A <c>paint-order</c> value (SVG 2, Painting): the order in which the fill, the stroke, and the markers of a shape or a
///     text are painted. The keywords that are left out follow in the default order (fill, stroke, markers), so the
///     property has six values, named by their resulting order.
/// </summary>
/// <remarks>New members may be added in a later version, so a <c>switch</c> over it needs a default case.</remarks>
public enum SvgPaintOrder
{
    /// <summary><c>normal</c> (and <c>fill stroke markers</c>): the fill, then the stroke, then the markers.</summary>
    Normal,

    /// <summary><c>fill markers stroke</c>.</summary>
    FillMarkersStroke,

    /// <summary><c>stroke fill markers</c> (and <c>stroke</c>).</summary>
    StrokeFillMarkers,

    /// <summary><c>stroke markers fill</c>.</summary>
    StrokeMarkersFill,

    /// <summary><c>markers fill stroke</c> (and <c>markers</c>).</summary>
    MarkersFillStroke,

    /// <summary><c>markers stroke fill</c>.</summary>
    MarkersStrokeFill,
}

/// <summary>An <c>image-rendering</c> value.</summary>
/// <remarks>The keyword set follows CSS Images, which may grow: new members may be added, so a <c>switch</c> over it needs a default case.</remarks>
public enum SvgImageRendering
{
    /// <summary><c>auto</c>.</summary>
    Auto,

    /// <summary><c>optimizeSpeed</c>.</summary>
    OptimizeSpeed,

    /// <summary><c>optimizeQuality</c>.</summary>
    OptimizeQuality,

    /// <summary><c>crisp-edges</c>.</summary>
    CrispEdges,

    /// <summary><c>pixelated</c>.</summary>
    Pixelated,

    /// <summary><c>smooth</c> (CSS Images 3): smooth interpolation, as <c>auto</c> does here.</summary>
    Smooth,

    /// <summary><c>high-quality</c> (CSS Images 3): the best interpolation, as <c>optimizeQuality</c> does here.</summary>
    HighQuality,
}

/// <summary>The kind of a <see cref="SvgFontWeight"/>.</summary>
/// <remarks>New members may be added in a later version, so a <c>switch</c> over it needs a default case.</remarks>
public enum SvgFontWeightKind
{
    /// <summary>A number from 1 to 1000 (the keywords <c>normal</c> and <c>bold</c> are 400 and 700).</summary>
    Number,

    /// <summary><c>bolder</c>, relative to the parent.</summary>
    Bolder,

    /// <summary><c>lighter</c>, relative to the parent.</summary>
    Lighter,
}

/// <summary>A <c>font-weight</c> value.</summary>
/// <param name="Kind">Whether the weight is a number or relative.</param>
/// <param name="Value">The number when <paramref name="Kind"/> is <see cref="SvgFontWeightKind.Number"/>.</param>
public readonly record struct SvgFontWeight(SvgFontWeightKind Kind, float Value)
{
    /// <summary>Gets the weight <c>normal</c>, 400.</summary>
    public static SvgFontWeight Normal => new(SvgFontWeightKind.Number, 400);

    /// <summary>Gets the weight <c>bold</c>, 700.</summary>
    public static SvgFontWeight Bold => new(SvgFontWeightKind.Number, 700);
}

/// <summary>A <c>font-size</c> keyword (CSS Fonts 4).</summary>
/// <remarks>New members may be added in a later version, so a <c>switch</c> over it needs a default case.</remarks>
public enum SvgFontSizeKeyword
{
    /// <summary><c>xx-small</c>.</summary>
    XxSmall,

    /// <summary><c>x-small</c>.</summary>
    XSmall,

    /// <summary><c>small</c>.</summary>
    Small,

    /// <summary><c>medium</c>.</summary>
    Medium,

    /// <summary><c>large</c>.</summary>
    Large,

    /// <summary><c>x-large</c>.</summary>
    XLarge,

    /// <summary><c>xx-large</c>.</summary>
    XxLarge,

    /// <summary><c>xxx-large</c>.</summary>
    XxxLarge,

    /// <summary><c>larger</c>, relative to the parent.</summary>
    Larger,

    /// <summary><c>smaller</c>, relative to the parent.</summary>
    Smaller,
}

/// <summary>A <c>font-size</c> value: a length, or one of the keywords.</summary>
/// <param name="Length">The length when the value is not a keyword.</param>
/// <param name="Keyword">The keyword, or <see langword="null"/> when the value is a length.</param>
public readonly record struct SvgFontSize(SvgLength Length, SvgFontSizeKeyword? Keyword = null)
{
    /// <summary>Creates a font size from a keyword.</summary>
    /// <param name="keyword">The keyword.</param>
    /// <returns>The font size.</returns>
    public static SvgFontSize FromKeyword(SvgFontSizeKeyword keyword) => new(default, keyword);

    /// <summary>Converts a length to a font size.</summary>
    /// <param name="length">The length.</param>
    /// <returns>The font size.</returns>
    public static implicit operator SvgFontSize(SvgLength length) => new(length);
}

/// <summary>A <c>baseline-shift</c> keyword (CSS Inline Layout 3).</summary>
/// <remarks>New members may be added in a later version, so a <c>switch</c> over it needs a default case.</remarks>
public enum SvgBaselineShiftKeyword
{
    /// <summary><c>baseline</c>: no shift.</summary>
    Baseline,

    /// <summary><c>sub</c>: lower the text to the subscript position.</summary>
    Sub,

    /// <summary><c>super</c>: raise the text to the superscript position.</summary>
    Super,
}

/// <summary>A <c>baseline-shift</c> value: a length (a percentage is of the line height), or one of the keywords.</summary>
/// <param name="Length">The length when the value is not a keyword.</param>
/// <param name="Keyword">The keyword, or <see langword="null"/> when the value is a length.</param>
public readonly record struct SvgBaselineShift(SvgLength Length, SvgBaselineShiftKeyword? Keyword = null)
{
    /// <summary>Creates a baseline shift from a keyword.</summary>
    /// <param name="keyword">The keyword.</param>
    /// <returns>The baseline shift.</returns>
    public static SvgBaselineShift FromKeyword(SvgBaselineShiftKeyword keyword) => new(default, keyword);

    /// <summary>Converts a length to a baseline shift.</summary>
    /// <param name="length">The length.</param>
    /// <returns>The baseline shift.</returns>
    public static implicit operator SvgBaselineShift(SvgLength length) => new(length);
}
