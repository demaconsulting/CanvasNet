using System.Numerics;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Svg.Model;
using Path = DemaConsulting.CanvasNet.Geometry.Path;

namespace DemaConsulting.CanvasNet.VegaLite.Scenegraph;

/// <content>
///     Paints: the fill (a color, or a gradient that takes its place) and the stroke of an item as the presentation attributes
///     of its element, by the rules of <see cref="ScenePainter"/>.
/// </content>
/// <remarks>
///     <para>
///         <b>Fill.</b> A solid fill is the color of the item with its opacity (<c>FillOpacity * Opacity</c>) folded into the
///         alpha, rounded as the painter rounds it, and a paint that is none, not a color, or fully transparent is
///         <c>fill="none"</c> (an SVG shape is black without a fill, so the fill is always written for a shape that can be
///         filled). The rule of the fill is nonzero, the default of SVG and the only rule of the painter.
///     </para>
///     <para>
///         <b>Gradient.</b> A <see cref="SceneGradient"/> that the painter can use (the start and end are numbers, at least one
///         stop has a usable color and offset, and the geometry has a bounding box) becomes a <c>linearGradient</c> in the user
///         space of the item. The painter places the start and end as fractions of the bounding box of the geometry, so the
///         builder works the same two points out and writes them as numbers, which is exact for any box (a gradient on a
///         <c>objectBoundingBox</c> is not drawn at all for a box with no width or height). The stops are those the painter
///         keeps: an unusable one is dropped, an offset is clamped to 0 to 1, and the alpha of every stop is scaled by the fill
///         opacity (the color without alpha and the alpha as <c>stop-opacity</c>); the spread is the default, pad. A gradient
///         that cannot be used is the solid fill, and one with an opacity of zero draws nothing, as in the painter.
///     </para>
///     <para>
///         <b>Stroke.</b> A stroke is written when the painter would draw it: its width (1 without one) can be drawn
///         (<see cref="ScenePainter.TryStrokeWidth"/>) and its paint is visible with its opacity (<c>StrokeOpacity * Opacity</c>)
///         folded in. The cap and the join are written where they are not the defaults of SVG and of the scene, the miter limit
///         where it is not 4 (the limit is held to 1 to 1,000 as the painter holds it), and a dash pattern where the painter
///         draws dashes (<see cref="ScenePainter.DashArray"/>: a pattern that is too fine or would make too many dashes, or that
///         is not made of lengths, is a solid stroke) with its pattern and offset in scene units, which is where the painter
///         works them out.
///     </para>
/// </remarks>
internal sealed partial class SceneSvgBuilder
{
    /// <summary>
    ///     Creates the interned style of an item: its fill and its stroke.
    /// </summary>
    /// <param name="item">The item whose paints apply.</param>
    /// <param name="geometry">Gives the outline of the item in its own units, which the bounds of a gradient and the length of a dashed stroke need; called at most once for each need.</param>
    /// <param name="fillable"><see langword="false"/> for an item that has no fill (a rule).</param>
    /// <returns>The style; null when the painter would paint nothing of the item (no fill and no stroke).</returns>
    private SvgStyle? PaintOf(SceneItem item, Func<Path> geometry, bool fillable = true)
    {
        var style = new SvgStyle();
        var drawn = false;
        if (fillable)
        {
            var fill = FillOf(item, geometry);
            style = style with { Fill = SvgValue<SvgPaint>.Of(fill ?? SvgPaintNone.Instance) };
            drawn = fill is not null;
        }

        if (ApplyStroke(ref style, item, geometry))
        {
            drawn = true;
        }

        return drawn ? SvgFactory.Share(style) : null;
    }

    /// <summary>
    ///     Resolves the fill of an item: its gradient when it has a usable one, else its solid fill.
    /// </summary>
    /// <param name="item">The item.</param>
    /// <param name="geometry">Gives the outline of the item.</param>
    /// <returns>The paint; null when nothing is painted.</returns>
    private SvgPaint? FillOf(SceneItem item, Func<Path> geometry)
    {
        if (item.FillGradient is { } gradient && TryGradient(item, gradient, geometry, out var paint))
        {
            return paint;
        }

        return CssPaint.TryResolvePaint(item.Fill, item.FillOpacity * item.Opacity, out var color) ? new SvgPaintColor(color) : null;
    }

    /// <summary>
    ///     Resolves the gradient of an item the way <see cref="ScenePainter"/> does.
    /// </summary>
    /// <param name="item">The item.</param>
    /// <param name="gradient">The gradient.</param>
    /// <param name="geometry">Gives the outline of the item in its own units.</param>
    /// <param name="paint">Receives the reference to the gradient, or null when the gradient is usable and nothing is visible (its opacity is zero).</param>
    /// <returns><see langword="true"/> when the gradient takes the place of the solid fill (even when nothing is visible); <see langword="false"/> when the item has no usable gradient.</returns>
    private bool TryGradient(SceneItem item, SceneGradient gradient, Func<Path> geometry, out SvgPaint? paint)
    {
        paint = null;
        if (!IsFinite(gradient.X1, gradient.Y1, gradient.X2, gradient.Y2))
        {
            return false;
        }

        // The stops: the alpha of each color is scaled by the fill opacity, and unusable stops are dropped
        var opacity = item.FillOpacity * item.Opacity;
        var stops = new List<SvgStop>(gradient.Stops.Count);
        foreach (var stop in gradient.Stops)
        {
            if (double.IsNaN(stop.Offset) || !CssColor.TryParse(stop.Color, out var parsed))
            {
                continue;
            }

            var color = CssPaint.WithOpacity(parsed, opacity);
            var stopStyle = new SvgStyle { StopColor = SvgValue<Rgba32>.Of(new Rgba32(color.R, color.G, color.B, 255)) };
            if (color.A < 255)
            {
                stopStyle = stopStyle with { StopOpacity = color.A / 255f };
            }

            stops.Add(new SvgStop { Offset = (float)Math.Clamp(stop.Offset, 0, 1), Style = SvgFactory.Share(stopStyle) });
        }

        var bounds = geometry().GetBounds(ScenePainter.DefaultFlattenTolerance);
        if (stops.Count == 0 || bounds.IsEmpty)
        {
            return false;
        }

        // The gradient vector in the units of the item: a fraction of its bounding box
        var start = new Vector2((float)(bounds.X + (gradient.X1 * bounds.Width)), (float)(bounds.Y + (gradient.Y1 * bounds.Height)));
        var end = new Vector2((float)(bounds.X + (gradient.X2 * bounds.Width)), (float)(bounds.Y + (gradient.Y2 * bounds.Height)));
        if (!float.IsFinite(start.X) || !float.IsFinite(start.Y) || !float.IsFinite(end.X) || !float.IsFinite(end.Y))
        {
            return false;
        }

        if (!(opacity > 0))
        {
            return true;
        }

        // The gradient holds its stops in a list that compares by content, which is what makes two gradients equal
        var key = new GradientKey(start, end, new SvgLinearGradient { Stops = stops }.Stops);
        if (!_gradients.TryGetValue(key, out var server))
        {
            server = new SvgLinearGradient
            {
                Id = "vl-gradient-" + (_gradients.Count + 1).ToString(System.Globalization.CultureInfo.InvariantCulture),
                Units = SvgUnits.UserSpaceOnUse,
                X1 = SvgLength.User(start.X),
                Y1 = SvgLength.User(start.Y),
                X2 = SvgLength.User(end.X),
                Y2 = SvgLength.User(end.Y),
                Stops = key.Stops,
            };
            _gradients.Add(key, server);
            _definitions.Add(server);
        }

        paint = new SvgPaintReference(new SvgRef<SvgPaintServer>(server.Id!), null);
        return true;
    }

    /// <summary>
    ///     Sets the stroke properties of a style, when the painter would stroke the item.
    /// </summary>
    /// <param name="style">The style being built.</param>
    /// <param name="item">The item whose stroke applies.</param>
    /// <param name="geometry">Gives the outline of the item, which bounds the number of dashes.</param>
    /// <returns><see langword="true"/> when the item is stroked.</returns>
    private bool ApplyStroke(ref SvgStyle style, SceneItem item, Func<Path> geometry)
    {
        if (!ScenePainter.TryStrokeWidth(item.StrokeWidth, _scale, out var width)
            || !CssPaint.TryResolvePaint(item.Stroke, item.StrokeOpacity * item.Opacity, out var color))
        {
            return false;
        }

        style = style with
        {
            Stroke = SvgValue<SvgPaint>.Of(new SvgPaintColor(color)),
            StrokeWidth = SvgLength.User(width),
        };
        switch (item.StrokeCap)
        {
            case "round":
                style = style with { StrokeLineCap = SvgLineCap.Round };
                break;
            case "square":
                style = style with { StrokeLineCap = SvgLineCap.Square };
                break;
            default:
                break;
        }

        switch (item.StrokeJoin)
        {
            case "round":
                style = style with { StrokeLineJoin = SvgLineJoin.Round };
                break;
            case "bevel":
                style = style with { StrokeLineJoin = SvgLineJoin.Bevel };
                break;
            default:
                break;
        }

        var miterLimit = ScenePainter.ResolveMiterLimit(item.StrokeMiterLimit);
        if (miterLimit.CompareTo(DefaultMiterLimit) != 0)
        {
            style = style with { StrokeMiterLimit = miterLimit };
        }

        // The painter draws a pattern that is too fine or would make too many dashes solid, so the SVG does too
        if (item.StrokeDash is { Count: > 0 } dash && ScenePainter.DashArray(dash, geometry(), _scale) is { } pattern)
        {
            style = style with { StrokeDashArray = SvgValue<IReadOnlyList<SvgLength>>.Of([.. pattern.Select(SvgLength.User)]) };
            var offset = (float)item.StrokeDashOffset;
            if (float.IsFinite(offset) && offset != 0)
            {
                style = style with { StrokeDashOffset = SvgLength.User(offset) };
            }
        }

        return true;
    }

    /// <summary>
    ///     What makes two gradients the same <c>linearGradient</c>: the start, the end, and the stops.
    /// </summary>
    /// <param name="Start">The start of the gradient vector in the units of the item.</param>
    /// <param name="End">The end of the gradient vector.</param>
    /// <param name="Stops">The stops.</param>
    private readonly record struct GradientKey(Vector2 Start, Vector2 End, IReadOnlyList<SvgStop> Stops);
}
