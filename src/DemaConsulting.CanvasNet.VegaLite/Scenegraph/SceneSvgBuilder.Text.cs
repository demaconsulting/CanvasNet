using System.Numerics;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Fonts;
using DemaConsulting.CanvasNet.Svg.Model;
using DemaConsulting.CanvasNet.VegaLite.Guides;

namespace DemaConsulting.CanvasNet.VegaLite.Scenegraph;

/// <content>
///     Text: each line of a text item is a <c>text</c> on its baseline with the anchor of the scene; a rotated item is a group that
///     turns about the position of the item.
/// </content>
/// <remarks>
///     <para>
///         The text that is drawn is the text the painter draws: the lines are trimmed and truncated to the limit of the item
///         with its ellipsis by the measurer of the render (the same <see cref="TextMeasurer.TextValue"/>), an empty line is not
///         written, and an item that the painter does not draw (<see cref="ScenePainter.IsDrawable(SceneText, float, out Rgba32)"/>:
///         a fill that is not visible, or a size, position, or offset that cannot be drawn) is not written. The lines sit at the
///         baselines of Vega's text mark (the baseline offset plus the line height times the line number, in scene units), and
///         the alignment of the item (left, center, or right) is the <c>text-anchor</c> at the anchor of the item moved by its
///         horizontal offset, so the layout of a line does not depend on the advances of the consumer's font.
///     </para>
///     <para>
///         The font is what the measurer of the render resolves the font request of the item to: the family names the
///         bundled face first, then the usual installed equivalents and the CSS generic family, so a reader without the bundled
///         font draws the metric-compatible one it has. The weight is 700 for a bold request and 400 otherwise, the style is
///         italic for an italic or oblique request, and the fill is the color of the item with its opacity folded in. The
///         painter fills text and never strokes it, so no stroke is written.
///     </para>
/// </remarks>
internal sealed partial class SceneSvgBuilder
{
    /// <summary>
    ///     Adds the <c>text</c> elements of a text item, when the painter would draw anything of it.
    /// </summary>
    /// <param name="nodes">The nodes of the enclosing group.</param>
    /// <param name="item">The text item.</param>
    private void AddText(List<SvgNode> nodes, SceneText item)
    {
        if (!ScenePainter.IsDrawable(item, _scale, out var color))
        {
            return;
        }

        var font = new TextFont(item.FontFamily, item.FontSize, item.FontWeight, item.FontStyle);
        var style = _pool.Intern(TextStyle(item, _measurer.Resolve(font), color));
        var limit = Math.Min(item.Limit, ScenePainter.MaxMagnitude);
        var step = TextMeasurer.LineHeight(item.FontSize, item.LineHeight);
        var baseline = item.Dy + TextMeasurer.BaselineOffset(item.Baseline, item.FontSize, item.LineHeight);
        var lines = new List<SvgNode>(item.Lines.Count);
        var carried = false;
        for (var i = 0; i < item.Lines.Count; i++)
        {
            var shown = _measurer.TextValue(item.Lines[i], font, limit, item.Ellipsis);
            var x = item.X + item.Dx;
            var y = item.Y + baseline + (i * step);
            if (shown.Length == 0 || !Writable(x, y))
            {
                continue;
            }

            var (text, changed) = XmlSafeText(shown);
            carried |= changed;
            lines.Add(new SvgText
            {
                Style = style,
                Space = SvgXmlSpace.Preserve,
                Position = At(x, y),
                Content = new EquatableArray<SvgNode>([new SvgTextRun(text)]),
                Class = RoleClass(item.Role),
            });
        }

        if (lines.Count == 0)
        {
            return;
        }

        if (carried)
        {
            _sink.Warn(
                "vl-text-missing-glyph: the text holds a character that SVG cannot carry (a control character or an unpaired surrogate); it is written as U+FFFD",
                item.Source,
                "svg-text");
        }

        // A rotated item turns clockwise about its position
        if (item.Angle % 360 != 0)
        {
            var radians = (float)(item.Angle % 360 * Math.PI / 180);
            nodes.Add(new SvgGroup
            {
                Transform = Matrix3x2.CreateRotation(radians, new Vector2((float)item.X, (float)item.Y)),
                Children = new EquatableArray<SvgNode>([.. lines]),
            });
            return;
        }

        nodes.AddRange(lines);
    }

    /// <summary>
    ///     Creates the style of the lines of a text item: the font, the size, the weight, the slant, the anchor, and the fill.
    /// </summary>
    /// <param name="item">The text item.</param>
    /// <param name="face">The face the font request resolves to.</param>
    /// <param name="color">The fill color with the opacity folded in.</param>
    /// <returns>The style, not yet interned.</returns>
    private static SvgStyle TextStyle(SceneText item, ResolvedFont face, Rgba32 color)
    {
        var style = new SvgStyle
        {
            Fill = SvgValue<SvgPaint>.Of(new SvgPaintColor(color)),
            FontFamily = SvgValue<EquatableArray<string>>.Of(Families(face)),
            FontSize = SvgValue<SvgLength>.Of(SvgLength.User((float)item.FontSize)),
            FontWeight = SvgValue<SvgFontWeight>.Of(new SvgFontWeight(SvgFontWeightKind.Number, TextMeasurer.IsBold(item.FontWeight) ? BoldWeight : NormalWeight)),
            FontStyle = SvgValue<SvgFontSlant>.Of(TextMeasurer.IsItalic(item.FontStyle) ? SvgFontSlant.Italic : SvgFontSlant.Normal),
        };
        switch (item.Align)
        {
            case "center":
                style.TextAnchor = SvgValue<SvgTextAnchor>.Of(SvgTextAnchor.Middle);
                break;
            case "right":
                style.TextAnchor = SvgValue<SvgTextAnchor>.Of(SvgTextAnchor.End);
                break;
            default:
                break;
        }

        return style;
    }

    /// <summary>
    ///     Creates the position of text that starts at a point.
    /// </summary>
    /// <param name="x">The x.</param>
    /// <param name="y">The y.</param>
    /// <returns>The position with one <c>x</c> and one <c>y</c>.</returns>
    private static SvgTextPosition At(double x, double y) =>
        new(
            new EquatableArray<SvgLength>([SvgLength.User((float)x)]),
            new EquatableArray<SvgLength>([SvgLength.User((float)y)]),
            default,
            default,
            default,
            null);
}
