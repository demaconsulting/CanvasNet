using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Drawing;
using DemaConsulting.CanvasNet.Fonts;
using DemaConsulting.CanvasNet.Svg.Model;
using DemaConsulting.CanvasNet.Svg.Serialization;
using static DemaConsulting.CanvasNet.Svg.ModelRenderer.SvgRenderSupport;

namespace DemaConsulting.CanvasNet.Svg.ModelRenderer;

/// <summary>
///     The computed presentation state that cascades down the walk: the inherited paint and stroke properties and the
///     accumulated opacity, with every length already resolved to user units where it is declared.
/// </summary>
/// <remarks>
///     The typed paints live here; <see cref="Basis"/> carries what length resolution needs (the viewport, the root
///     viewport, and the font bases) and is the only part of <see cref="RenderState"/> this renderer reads. Opacity is
///     not inherited by SVG; it is multiplied down the tree and folded into each paint.
/// </remarks>
/// <param name="Fill">The <c>fill</c> paint.</param>
/// <param name="Stroke">The <c>stroke</c> paint.</param>
/// <param name="FillOpacity">The <c>fill-opacity</c>, 0 to 1.</param>
/// <param name="StrokeOpacity">The <c>stroke-opacity</c>, 0 to 1.</param>
/// <param name="Opacity">The accumulated <c>opacity</c> product down the tree.</param>
/// <param name="FillRule">The <c>fill-rule</c>.</param>
/// <param name="StrokeWidth">The <c>stroke-width</c> in local user units.</param>
/// <param name="StrokeLineCap">The <c>stroke-linecap</c>.</param>
/// <param name="StrokeLineJoin">The <c>stroke-linejoin</c>.</param>
/// <param name="StrokeMiterLimit">The <c>stroke-miterlimit</c>.</param>
/// <param name="StrokeDashArray">The resolved <c>stroke-dasharray</c>, or <see langword="null"/> for a solid stroke.</param>
/// <param name="StrokeDashOffset">The <c>stroke-dashoffset</c> in local user units.</param>
/// <param name="MarkerStart">The <c>marker-start</c> reference, or <see langword="null"/> for <c>none</c>.</param>
/// <param name="MarkerMid">The <c>marker-mid</c> reference, or <see langword="null"/> for <c>none</c>.</param>
/// <param name="MarkerEnd">The <c>marker-end</c> reference, or <see langword="null"/> for <c>none</c>.</param>
/// <param name="PixelatedImages">Whether the inherited <c>image-rendering</c> selects nearest-neighbor sampling.</param>
/// <param name="Basis">The state length resolution reads: the viewport and the font and root bases.</param>
/// <param name="Fonts">The font environment of the render, which resolves the font of a family, weight, and style.</param>
/// <param name="OwnOpacity">The element's own <c>opacity</c> (not accumulated), which a child's <c>opacity: inherit</c> takes.</param>
/// <param name="ClipRule">The inherited <c>clip-rule</c>, which a child of a <c>clipPath</c> clips with (CSS Masking 1: inherited).</param>
/// <param name="Color">The inherited <c>color</c>, which <c>currentColor</c> stands for.</param>
/// <param name="Visible">
///     Whether the inherited <c>visibility</c> is <c>visible</c>: a hidden element paints nothing but keeps its place in the
///     layout, and a descendant that says <c>visible</c> is painted (CSS 2.1, 11.2); <c>collapse</c> is hidden for SVG.
/// </param>
/// <param name="PaintOrder">The inherited <c>paint-order</c>, the order of the fill, the stroke, and the markers.</param>
internal sealed record ModelState(
    SvgPaint Fill,
    SvgPaint Stroke,
    float FillOpacity,
    float StrokeOpacity,
    float Opacity,
    FillRule FillRule,
    float StrokeWidth,
    LineCap StrokeLineCap,
    LineJoin StrokeLineJoin,
    float StrokeMiterLimit,
    IReadOnlyList<float>? StrokeDashArray,
    float StrokeDashOffset,
    SvgRef<SvgMarker>? MarkerStart,
    SvgRef<SvgMarker>? MarkerMid,
    SvgRef<SvgMarker>? MarkerEnd,
    bool PixelatedImages,
    RenderState Basis,
    FontEnvironment Fonts,
    float OwnOpacity = 1f,
    FillRule ClipRule = FillRule.NonZero,
    Rgba32 Color = default,
    bool Visible = true,
    SvgPaintOrder PaintOrder = SvgPaintOrder.Normal)
{
    /// <summary>The initial <c>fill</c>: opaque black.</summary>
    public static readonly SvgPaint InitialFill = new SvgPaintColor(new Rgba32(0, 0, 0, 255));

    /// <summary>The initial <c>color</c>: opaque black (the canvas text color of a standalone document).</summary>
    public static readonly Rgba32 InitialColor = new(0, 0, 0, 255);

    /// <summary>Creates the state every document starts with: the initial value of each property.</summary>
    /// <param name="basis">The length-resolution basis of the root.</param>
    /// <param name="fonts">The font environment of the render.</param>
    /// <returns>The initial state.</returns>
    public static ModelState Initial(RenderState basis, FontEnvironment fonts) => new(
        InitialFill,
        SvgPaintNone.Instance,
        1f,
        1f,
        1f,
        FillRule.NonZero,
        1f,
        LineCap.Butt,
        LineJoin.Miter,
        4f,
        null,
        0f,
        null,
        null,
        null,
        false,
        basis,
        fonts,
        Color: InitialColor);

    /// <summary>
    ///     Starts a fresh cascade (the initial values) for content that does not inherit its referencing element's
    ///     presentation (<c>clipPath</c>, <c>mask</c>, <c>marker</c>, and <c>pattern</c> content), keeping the viewport and
    ///     the root bases.
    /// </summary>
    /// <param name="outer">The state of the referencing element.</param>
    /// <returns>The initial state carrying the viewport and root bases of <paramref name="outer"/>.</returns>
    public static ModelState InitialWithin(ModelState outer) => Initial(RenderState.InitialWithin(outer.Basis), outer.Fonts);
}

internal static partial class SvgModelRenderer
{
    /// <summary>
    ///     Applies the specified style of an element on top of the inherited state, the typed counterpart of
    ///     <c>ApplyPresentationAttributes</c>.
    /// </summary>
    /// <param name="parent">The inherited state.</param>
    /// <param name="element">The element whose style is applied.</param>
    /// <param name="isRoot">Whether the element is the root, whose font size and line height are the <c>rem</c> and <c>rlh</c> basis.</param>
    /// <returns>The element's computed state.</returns>
    /// <exception cref="InvalidDataException">Thrown when a length property does not resolve to a finite, in-bound value.</exception>
    /// <remarks>
    ///     An unspecified value and the CSS-wide <c>inherit</c> take the parent's value and <c>initial</c> takes the
    ///     property's initial one (<c>unset</c> is already turned into one of the two by the reader). The <c>opacity</c> is not
    ///     inherited: <c>inherit</c> takes the parent's own opacity and <c>initial</c> and <c>unset</c> the initial 1. A line
    ///     join the drawing does not know (<c>miter-clip</c>, <c>arcs</c>) keeps the inherited value.
    /// </remarks>
    private static ModelState ApplyStyle(ModelState parent, SvgElement element, bool isRoot = false)
    {
        var style = element.Style;

        // Nothing specified: the state is the parent's, exactly (the element's own opacity is the initial 1; the root still
        // records its own font size as the root's)
        if (ReferenceEquals(style, SvgStyle.Empty))
        {
            // The font metrics behind ex and ch are created at the first element that needs them
            var inherited = parent.Basis.FontMetrics is null
                ? parent.Basis with { FontMetrics = new FontRelativeMetrics(() => parent.Fonts.Resolve(parent.Basis.FontFamily, parent.Basis.FontWeight, parent.Basis.FontStyle)) }
                : parent.Basis;
            var state = parent with { Basis = inherited, OwnOpacity = 1f };
            return isRoot
                ? state with { Basis = inherited with { RootFontSize = inherited.FontSize, RootLineHeight = inherited.LineHeight } }
                : state;
        }

        // opacity is not inherited: inherit takes the parent's own opacity, and unset and initial the initial value 1
        var ownOpacity = style.Opacity.Kind switch
        {
            SvgValueKind.Value => style.Opacity.Value,
            SvgValueKind.Inherit => parent.OwnOpacity,
            _ => 1f
        };

        // Every length of this element resolves against the viewport and font in force at the element
        var basis = ApplyFontStyle(parent.Basis, style, parent.Fonts, isRoot);
        return parent with
        {
            Basis = basis,
            Fill = Pick(style.Fill, parent.Fill, ModelState.InitialFill),
            Stroke = Pick(style.Stroke, parent.Stroke, SvgPaintNone.Instance),
            FillOpacity = Pick(style.FillOpacity, parent.FillOpacity, 1f),
            StrokeOpacity = Pick(style.StrokeOpacity, parent.StrokeOpacity, 1f),
            Opacity = parent.Opacity * ownOpacity,
            OwnOpacity = ownOpacity,
            FillRule = style.FillRule.Kind switch
            {
                SvgValueKind.Value => ToFillRule(style.FillRule.Value),
                SvgValueKind.Initial => FillRule.NonZero,
                _ => parent.FillRule
            },
            ClipRule = style.ClipRule.Kind switch
            {
                SvgValueKind.Value => ToFillRule(style.ClipRule.Value),
                SvgValueKind.Initial => FillRule.NonZero,
                _ => parent.ClipRule
            },
            Color = style.Color.Kind switch
            {
                SvgValueKind.Value => style.Color.Value,
                SvgValueKind.Initial => ModelState.InitialColor,
                _ => parent.Color
            },
            StrokeWidth = ResolveLengthProperty(style.StrokeWidth, "stroke-width", basis, parent.StrokeWidth, 1f),
            StrokeLineCap = style.StrokeLineCap.Kind switch
            {
                SvgValueKind.Value => ToLineCap(style.StrokeLineCap.Value),
                SvgValueKind.Initial => LineCap.Butt,
                _ => parent.StrokeLineCap
            },
            StrokeLineJoin = style.StrokeLineJoin.Kind switch
            {
                SvgValueKind.Value => ToLineJoin(style.StrokeLineJoin.Value, parent.StrokeLineJoin),
                SvgValueKind.Initial => LineJoin.Miter,
                _ => parent.StrokeLineJoin
            },
            StrokeMiterLimit = Pick(style.StrokeMiterLimit, parent.StrokeMiterLimit, 4f),
            StrokeDashArray = ResolveDashArray(style.StrokeDashArray, parent.StrokeDashArray, basis),
            StrokeDashOffset = ResolveLengthProperty(style.StrokeDashOffset, "stroke-dashoffset", basis, parent.StrokeDashOffset, 0f),
            MarkerStart = PickMarker(style.MarkerStart, parent.MarkerStart),
            MarkerMid = PickMarker(style.MarkerMid, parent.MarkerMid),
            MarkerEnd = PickMarker(style.MarkerEnd, parent.MarkerEnd),
            PixelatedImages = style.ImageRendering.Kind switch
            {
                SvgValueKind.Value => IsPixelated(style.ImageRendering.Value),
                SvgValueKind.Initial => false,
                _ => parent.PixelatedImages
            },
            Visible = style.Visibility.Kind switch
            {
                SvgValueKind.Value => style.Visibility.Value == SvgVisibility.Visible,
                SvgValueKind.Initial => true,
                _ => parent.Visible
            },
            PaintOrder = Pick(style.PaintOrder, parent.PaintOrder, SvgPaintOrder.Normal)
        };
    }

    /// <summary>
    ///     Applies the font properties and the text properties that inherit with them (<c>text-anchor</c>,
    ///     <c>letter-spacing</c>, <c>word-spacing</c>) of an element on top of the inherited basis, the typed counterpart of
    ///     the font part of <c>ApplyPresentationAttributes</c>.
    /// </summary>
    /// <param name="parent">The inherited basis.</param>
    /// <param name="style">The element's specified style.</param>
    /// <param name="fonts">The font environment, which resolves the font behind <c>ex</c> and <c>ch</c>.</param>
    /// <param name="isRoot">Whether the element is the root, whose font size and line height are the <c>rem</c> and <c>rlh</c> basis.</param>
    /// <returns>The basis at the element.</returns>
    /// <remarks>
    ///     The shared helpers read these properties as text, so the renderer hands them the text of the typed value
    ///     (a length is written back from its literal), so a size keyword, a math expression, and a percentage resolve as CSS
    ///     says. A relative <c>font-weight</c> (<c>bolder</c> or <c>lighter</c>) is computed from the inherited weight by the
    ///     table of CSS Fonts 4 (<see cref="ComputeFontWeight"/>), a <c>font-style</c> of <c>oblique</c> is
    ///     <c>italic</c>, and <c>text-anchor</c> takes <c>inherit</c> and <c>initial</c> as the inherited value.
    /// </remarks>
    private static RenderState ApplyFontStyle(RenderState parent, SvgStyle style, FontEnvironment fonts, bool isRoot)
    {
        var fontSize = ResolveFontSize(null, ValueText(style.FontSize), null, parent);
        var fontFamily = style.FontFamily.Kind switch
        {
            SvgValueKind.Value => SvgValueFormatter.FontFamily(style.FontFamily.Value!),
            SvgValueKind.Initial => null,
            _ => parent.FontFamily
        };
        var fontWeight = style.FontWeight.Kind switch
        {
            SvgValueKind.Value => ComputeFontWeight(style.FontWeight.Value, parent.FontWeight),
            SvgValueKind.Initial => 400,
            _ => parent.FontWeight
        };
        var fontStyle = style.FontStyle.Kind switch
        {
            SvgValueKind.Value => style.FontStyle.Value == SvgFontSlant.Normal ? SvgFontStyle.Normal : SvgFontStyle.Italic,
            SvgValueKind.Initial => SvgFontStyle.Normal,
            _ => parent.FontStyle
        };

        var metrics = parent.FontMetrics != null &&
                      parent.FontFamily == fontFamily && parent.FontWeight == fontWeight && parent.FontStyle == fontStyle
            ? parent.FontMetrics
            : new FontRelativeMetrics(() => fonts.Resolve(fontFamily, fontWeight, fontStyle));
        var fontState = parent with
        {
            FontFamily = fontFamily,
            FontSize = fontSize,
            FontWeight = fontWeight,
            FontStyle = fontStyle,
            FontMetrics = metrics,
            RootFontSize = isRoot ? fontSize : parent.RootFontSize
        };

        var lineHeight = ResolveComputedLineHeight(ValueText(style.LineHeight), null, fontState, parent);
        fontState = fontState with { LineHeight = lineHeight, RootLineHeight = isRoot ? lineHeight : parent.RootLineHeight };

        return fontState with
        {
            TextAnchor = style.TextAnchor.Kind switch
            {
                SvgValueKind.Value => ToTextAnchor(style.TextAnchor.Value),
                SvgValueKind.Initial => TextAnchor.Start,
                _ => parent.TextAnchor
            },
            LetterSpacing = ResolveTextSpacing(ValueText(style.LetterSpacing), null, fontState, parent.LetterSpacing),
            WordSpacing = ResolveTextSpacing(ValueText(style.WordSpacing), null, fontState, parent.WordSpacing)
        };
    }

    /// <summary>
    ///     Computes the <c>font-weight</c> of an element from its specified value and the inherited weight.
    /// </summary>
    /// <param name="specified">The specified value: a number, <c>bolder</c>, or <c>lighter</c> (the keywords <c>normal</c>
    /// and <c>bold</c> are the numbers 400 and 700 when they are parsed).</param>
    /// <param name="inherited">The computed weight of the parent.</param>
    /// <returns>
    ///     A number is the weight itself (its fraction dropped; a weight of 349.9 is 349, which is exact at every threshold
    ///     of the table because the thresholds are whole numbers). <c>bolder</c> and <c>lighter</c> follow the table of
    ///     CSS Fonts Level 4, "Relative weights": <c>bolder</c> gives 400 below 350, 700 from 350 to 549, 900 from 550 to 899,
    ///     and no change from 900 (a weight of 1000 stays 1000); <c>lighter</c> gives 100 from 100 to 549 (a weight below
    ///     100 stays), 400 from 550 to 749, and 700 from 750.
    /// </returns>
    private static int ComputeFontWeight(SvgFontWeight specified, int inherited) => specified.Kind switch
    {
        SvgFontWeightKind.Bolder => inherited switch
        {
            < 350 => 400,
            < 550 => 700,
            < 900 => 900,
            _ => inherited
        },
        SvgFontWeightKind.Lighter => inherited switch
        {
            < 100 => inherited,
            < 550 => 100,
            < 750 => 400,
            _ => 700
        },
        _ => (int)specified.Value
    };

    /// <summary>Writes a specified length-valued font property back as text for the text resolver.</summary>
    /// <param name="value">The specified value.</param>
    /// <returns>The length text, <c>inherit</c>, <c>initial</c>, or <see langword="null"/> when nothing was specified.</returns>
    private static string? ValueText(SvgValue<SvgLength> value) => value.Kind switch
    {
        SvgValueKind.Value => Describe(value.Value),
        SvgValueKind.Inherit => "inherit",
        SvgValueKind.Initial => "initial",
        _ => null
    };

    /// <summary>Writes a specified <c>font-size</c> back as text for the text resolver.</summary>
    /// <param name="value">The specified value.</param>
    /// <returns>The keyword or length text, <c>inherit</c>, <c>initial</c>, or <see langword="null"/> when nothing was specified.</returns>
    private static string? ValueText(SvgValue<SvgFontSize> value) => value.Kind switch
    {
        SvgValueKind.Value => value.Value.Keyword is { } keyword ? SvgKeywords.FontSizeKeyword.ToText(keyword) : Describe(value.Value.Length),
        SvgValueKind.Inherit => "inherit",
        SvgValueKind.Initial => "initial",
        _ => null
    };

    /// <summary>Maps the model's <c>text-anchor</c> to the drawing one.</summary>
    /// <param name="anchor">The model value.</param>
    /// <returns>The codec value.</returns>
    private static TextAnchor ToTextAnchor(SvgTextAnchor anchor) => anchor switch
    {
        SvgTextAnchor.Middle => TextAnchor.Middle,
        SvgTextAnchor.End => TextAnchor.End,
        _ => TextAnchor.Start
    };

    /// <summary>Picks the computed value of an inherited marker reference from its specified value.</summary>
    /// <param name="specified">The specified value.</param>
    /// <param name="inherited">The parent's computed value.</param>
    /// <returns>The reference for an explicit one, <see langword="null"/> for <c>none</c>, otherwise <paramref name="inherited"/>.</returns>
    private static SvgRef<SvgMarker>? PickMarker(SvgValue<SvgRef<SvgMarker>> specified, SvgRef<SvgMarker>? inherited) => specified.Kind switch
    {
        SvgValueKind.Value => specified.Value,
        SvgValueKind.Initial => null,
        _ => inherited
    };

    /// <summary>Tells whether an <c>image-rendering</c> keyword selects nearest-neighbor sampling.</summary>
    /// <param name="rendering">The keyword.</param>
    /// <returns><see langword="true"/> for <c>pixelated</c>, <c>crisp-edges</c>, and <c>optimizeSpeed</c>.</returns>
    private static bool IsPixelated(SvgImageRendering rendering) =>
        rendering is SvgImageRendering.Pixelated or SvgImageRendering.CrispEdges or SvgImageRendering.OptimizeSpeed;

    /// <summary>Picks the computed value of one property from its specified value.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="specified">The specified value.</param>
    /// <param name="inherited">The parent's computed value.</param>
    /// <param name="initial">The property's initial value.</param>
    /// <returns>The value for an explicit one, <paramref name="initial"/> for <c>initial</c>, otherwise <paramref name="inherited"/>.</returns>
    private static T Pick<T>(SvgValue<T> specified, T inherited, T initial) => specified.Kind switch
    {
        SvgValueKind.Value => specified.Value!,
        SvgValueKind.Initial => initial,
        _ => inherited
    };

    /// <summary>Resolves a length-valued inherited property (<c>stroke-width</c> or <c>stroke-dashoffset</c>).</summary>
    /// <param name="specified">The specified value.</param>
    /// <param name="name">The property name, for messages.</param>
    /// <param name="basis">The state the length resolves against.</param>
    /// <param name="inherited">The parent's computed value.</param>
    /// <param name="initial">The property's initial value.</param>
    /// <returns>The computed value in user units.</returns>
    private static float ResolveLengthProperty(SvgValue<SvgLength> specified, string name, RenderState basis, float inherited, float initial) =>
        specified.Kind switch
        {
            SvgValueKind.Value => ResolveStrict(specified.Value, name, basis, PercentageAxis.Diagonal),
            SvgValueKind.Initial => initial,
            _ => inherited
        };

    /// <summary>Resolves <c>stroke-dasharray</c>: <c>none</c>, a list that is not usable, and a list of lengths.</summary>
    /// <param name="specified">The specified value; an empty list is <c>none</c>.</param>
    /// <param name="inherited">The parent's computed dash array.</param>
    /// <param name="basis">The state the lengths resolve against.</param>
    /// <returns>The dash array in user units, or <see langword="null"/> for a solid stroke.</returns>
    /// <remarks>A list holding a negative entry or only zeros is tolerated as no dashing.</remarks>
    private static IReadOnlyList<float>? ResolveDashArray(SvgValue<IReadOnlyList<SvgLength>> specified, IReadOnlyList<float>? inherited, RenderState basis)
    {
        switch (specified.Kind)
        {
            case SvgValueKind.Unspecified or SvgValueKind.Inherit:
                return inherited;
            case SvgValueKind.Initial:
                return null;
        }

        var lengths = specified.Value!;
        if (lengths.Count == 0)
        {
            return null;
        }

        var numbers = new List<float>(lengths.Count);
        foreach (var length in lengths)
        {
            numbers.Add(ResolveStrict(length, "stroke-dasharray", basis, PercentageAxis.Diagonal));
        }

        return numbers.Exists(v => v < 0f) || numbers.TrueForAll(v => v.Equals(0f)) ? null : numbers;
    }

    /// <summary>Resolves a length strictly: one that is not valid is a corrupt document.</summary>
    /// <param name="length">The specified length.</param>
    /// <param name="name">The attribute or property name, for the message.</param>
    /// <param name="basis">The state supplying the unit and percentage bases.</param>
    /// <param name="axis">Which basis a percentage resolves against.</param>
    /// <returns>The user-unit value.</returns>
    /// <exception cref="InvalidDataException">Thrown when the length is not finite or exceeds the magnitude bound.</exception>
    private static float ResolveStrict(SvgLength length, string name, RenderState basis, PercentageAxis axis)
    {
        if (TryResolveSvgLength(length, basis, axis, out var value, out var error))
        {
            return value;
        }

        var shown = Describe(length);
        throw new InvalidDataException($"The '{name}' value '{(shown.Length > 100 ? shown[..100] + "..." : shown)}' is not a valid length: {error}.");
    }

    /// <summary>Resolves an optional length strictly.</summary>
    /// <param name="length">The specified length, or <see langword="null"/> when absent.</param>
    /// <param name="name">The attribute name, for the message.</param>
    /// <param name="basis">The state supplying the unit and percentage bases.</param>
    /// <param name="axis">Which basis a percentage resolves against.</param>
    /// <returns>The user-unit value, or <see langword="null"/> when absent.</returns>
    private static float? ResolveOptional(SvgLength? length, string name, RenderState basis, PercentageAxis axis) =>
        length is { } value ? ResolveStrict(value, name, basis, axis) : null;

    /// <summary>Writes a length back as text for an error message.</summary>
    /// <param name="length">The length.</param>
    /// <returns>The expression, or the number with its unit.</returns>
    private static string Describe(SvgLength length) =>
        length.Expression ??
        length.Value.ToString("0.#########", System.Globalization.CultureInfo.InvariantCulture) + SvgKeywords.Unit.ToText(length.Unit);

    /// <summary>Maps the model's fill rule to the drawing one.</summary>
    /// <param name="rule">The model value.</param>
    /// <returns>The drawing value.</returns>
    private static FillRule ToFillRule(SvgFillRule rule) => rule == SvgFillRule.EvenOdd ? FillRule.EvenOdd : FillRule.NonZero;

    /// <summary>Maps the model's line cap to the drawing one.</summary>
    /// <param name="cap">The model value.</param>
    /// <returns>The drawing value.</returns>
    private static LineCap ToLineCap(SvgLineCap cap) => cap switch
    {
        SvgLineCap.Round => LineCap.Round,
        SvgLineCap.Square => LineCap.Square,
        _ => LineCap.Butt
    };

    /// <summary>Maps the model's line join to the drawing one, keeping the inherited join for one the drawing does not know.</summary>
    /// <param name="join">The model value.</param>
    /// <param name="inherited">The parent's join.</param>
    /// <returns>The drawing value.</returns>
    private static LineJoin ToLineJoin(SvgLineJoin join, LineJoin inherited) => join switch
    {
        SvgLineJoin.Miter => LineJoin.Miter,
        SvgLineJoin.Round => LineJoin.Round,
        SvgLineJoin.Bevel => LineJoin.Bevel,
        _ => inherited
    };
}
