using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Drawing;
using DemaConsulting.CanvasNet.Svg.Model;
using static DemaConsulting.CanvasNet.Svg.SvgCodec;

namespace DemaConsulting.CanvasNet.Svg.ModelRenderer;

/// <summary>
///     The computed presentation state that cascades down the walk: the inherited paint and stroke properties and the
///     accumulated opacity, with every length already resolved to user units where it is declared.
/// </summary>
/// <remarks>
///     The element renderer keeps the same information in <see cref="RenderState"/> with the paints as unparsed text. The
///     typed paints live here instead; <see cref="Basis"/> carries what length resolution needs (the viewport, the root
///     viewport, and the font bases) and is the only part of <see cref="RenderState"/> this renderer reads. Opacity is
///     not inherited by SVG; as in the element renderer it is multiplied down the tree and folded into each paint.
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
/// <param name="OwnOpacity">The element's own <c>opacity</c> (not accumulated), which a child's <c>opacity: inherit</c> takes.</param>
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
    float OwnOpacity = 1f)
{
    /// <summary>The initial <c>fill</c>: opaque black.</summary>
    public static readonly SvgPaint InitialFill = new SvgPaintColor(new Rgba32(0, 0, 0, 255));

    /// <summary>Creates the state every document starts with: the initial value of each property.</summary>
    /// <param name="basis">The length-resolution basis of the root.</param>
    /// <returns>The initial state.</returns>
    public static ModelState Initial(RenderState basis) => new(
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
        basis);

    /// <summary>
    ///     Starts a fresh cascade (the initial values) for content that does not inherit its referencing element's
    ///     presentation (<c>clipPath</c>, <c>mask</c>, <c>marker</c>, and <c>pattern</c> content), keeping the viewport and
    ///     the root bases.
    /// </summary>
    /// <param name="outer">The state of the referencing element.</param>
    /// <returns>The initial state carrying the viewport and root bases of <paramref name="outer"/>.</returns>
    public static ModelState InitialWithin(ModelState outer) => Initial(RenderState.InitialWithin(outer.Basis));
}

internal static partial class SvgModelRenderer
{
    /// <summary>
    ///     Applies the specified style of an element on top of the inherited state, the typed counterpart of
    ///     <c>ApplyPresentationAttributes</c>.
    /// </summary>
    /// <param name="parent">The inherited state.</param>
    /// <param name="element">The element whose style is applied.</param>
    /// <returns>The element's computed state.</returns>
    /// <exception cref="InvalidDataException">Thrown when a length property does not resolve to a finite, in-bound value.</exception>
    /// <remarks>
    ///     An unspecified value and the CSS-wide <c>inherit</c> take the parent's value and <c>initial</c> takes the
    ///     property's initial one, as the element renderer does for <c>inherit</c> (and for <c>unset</c>, which the reader
    ///     already turns into one of the two); the element renderer does not interpret <c>initial</c>, so
    ///     <see cref="SvgModelFeatures"/> still reports a document that uses a keyword. The <c>opacity</c> is not
    ///     inherited: <c>inherit</c> takes the parent's own opacity and <c>initial</c> and <c>unset</c> the initial 1, as there. A line join the element renderer does not
    ///     know (<c>miter-clip</c>, <c>arcs</c>) keeps the inherited value, as it does there.
    /// </remarks>
    private static ModelState ApplyStyle(ModelState parent, SvgElement element)
    {
        var style = element.Style;

        // Nothing specified: the state is the parent's, exactly (the element's own opacity is the initial 1)
        if (ReferenceEquals(style, SvgStyle.Empty))
        {
            return parent with { OwnOpacity = 1f };
        }

        // opacity is not inherited: inherit takes the parent's own opacity, and unset and initial the initial value 1
        var ownOpacity = style.Opacity.Kind switch
        {
            SvgValueKind.Value => style.Opacity.Value,
            SvgValueKind.Inherit => parent.OwnOpacity,
            _ => 1f
        };

        // Every length of this element resolves against the viewport and font in force at the element
        var basis = parent.Basis;
        return parent with
        {
            Fill = Pick(style.Fill, parent.Fill, ModelState.InitialFill),
            Stroke = Pick(style.Stroke, parent.Stroke, SvgPaintNone.Instance),
            FillOpacity = Pick(style.FillOpacity, parent.FillOpacity, 1f),
            StrokeOpacity = Pick(style.StrokeOpacity, parent.StrokeOpacity, 1f),
            Opacity = parent.Opacity * ownOpacity,
            OwnOpacity = ownOpacity,
            FillRule = style.FillRule.Kind == SvgValueKind.Value ? ToFillRule(style.FillRule.Value) : parent.FillRule,
            StrokeWidth = ResolveLengthProperty(style.StrokeWidth, "stroke-width", basis, parent.StrokeWidth, 1f),
            StrokeLineCap = style.StrokeLineCap.Kind == SvgValueKind.Value ? ToLineCap(style.StrokeLineCap.Value) : parent.StrokeLineCap,
            StrokeLineJoin = style.StrokeLineJoin.Kind == SvgValueKind.Value ? ToLineJoin(style.StrokeLineJoin.Value, parent.StrokeLineJoin) : parent.StrokeLineJoin,
            StrokeMiterLimit = Pick(style.StrokeMiterLimit, parent.StrokeMiterLimit, 4f),
            StrokeDashArray = ResolveDashArray(style.StrokeDashArray, parent.StrokeDashArray, basis),
            StrokeDashOffset = ResolveLengthProperty(style.StrokeDashOffset, "stroke-dashoffset", basis, parent.StrokeDashOffset, 0f),
            MarkerStart = PickMarker(style.MarkerStart, parent.MarkerStart),
            MarkerMid = PickMarker(style.MarkerMid, parent.MarkerMid),
            MarkerEnd = PickMarker(style.MarkerEnd, parent.MarkerEnd),
            PixelatedImages = style.ImageRendering.Kind == SvgValueKind.Value ? IsPixelated(style.ImageRendering.Value) : parent.PixelatedImages
        };
    }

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
    /// <remarks>A list holding a negative entry or only zeros is tolerated as no dashing, as in the element renderer.</remarks>
    private static IReadOnlyList<float>? ResolveDashArray(SvgValue<EquatableArray<SvgLength>> specified, IReadOnlyList<float>? inherited, RenderState basis)
    {
        switch (specified.Kind)
        {
            case SvgValueKind.Unspecified or SvgValueKind.Inherit:
                return inherited;
            case SvgValueKind.Initial:
                return null;
        }

        var lengths = specified.Value;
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
        length.Expression ?? string.Create(
            System.Globalization.CultureInfo.InvariantCulture,
            $"{length.Literal ?? length.Value}{SvgKeywords.Unit.ToText(length.Unit)}");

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

    /// <summary>Maps the model's line join to the drawing one, keeping the inherited join for one the element renderer does not know.</summary>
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
