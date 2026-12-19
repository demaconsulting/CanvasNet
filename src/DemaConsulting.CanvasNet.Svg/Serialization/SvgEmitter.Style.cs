using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Svg.Model;

namespace DemaConsulting.CanvasNet.Svg.Serialization;

/// <summary>The style half of <see cref="SvgEmitter"/>: writes an element's specified style as presentation attributes.</summary>
internal sealed partial class SvgEmitter
{
    /// <summary>Writes every specified property of a style as an attribute, in a fixed order.</summary>
    /// <param name="s">The style.</param>
    private void WriteStyle(SvgStyle s)
    {
        if (ReferenceEquals(s, SvgStyle.Empty))
        {
            return;
        }

        // Paint
        Property("color", s.Color, SvgValueFormatter.Color);
        Property("display", s.Display, d => d switch { SvgDisplay.None => "none", SvgDisplay.Contents => "contents", _ => "inline" });
        Property("fill", s.Fill, SvgValueFormatter.Paint);
        Property("fill-opacity", s.FillOpacity, SvgValueFormatter.Number);
        Property("fill-rule", s.FillRule, SvgKeywords.FillRule.ToText);
        Property("stroke", s.Stroke, SvgValueFormatter.Paint);
        Property("stroke-opacity", s.StrokeOpacity, SvgValueFormatter.Number);
        Property("clip-rule", s.ClipRule, SvgKeywords.FillRule.ToText);
        Property("image-rendering", s.ImageRendering, SvgKeywords.ImageRendering.ToText);
        Property("visibility", s.Visibility, SvgKeywords.Visibility.ToText);
        Property("paint-order", s.PaintOrder, SvgKeywords.PaintOrder.ToText);

        // Stroke
        Property("stroke-width", s.StrokeWidth, SvgValueFormatter.Length);
        Property("stroke-linecap", s.StrokeLineCap, SvgKeywords.LineCap.ToText);
        Property("stroke-linejoin", s.StrokeLineJoin, SvgKeywords.LineJoin.ToText);
        Property("stroke-miterlimit", s.StrokeMiterLimit, SvgValueFormatter.Number);
        Property("stroke-dasharray", s.StrokeDashArray, a => a.Count == 0 ? "none" : SvgValueFormatter.Lengths(a));
        Property("stroke-dashoffset", s.StrokeDashOffset, SvgValueFormatter.Length);

        // Font
        Property("font-family", s.FontFamily, SvgValueFormatter.FontFamily);
        Property("font-size", s.FontSize, SvgValueFormatter.FontSize);
        Property("font-weight", s.FontWeight, SvgValueFormatter.FontWeight);
        Property("font-style", s.FontStyle, SvgKeywords.FontSlant.ToText);
        Property("letter-spacing", s.LetterSpacing, SvgValueFormatter.Length, "normal");
        Property("word-spacing", s.WordSpacing, SvgValueFormatter.Length, "normal");

        // Text
        Property("text-anchor", s.TextAnchor, SvgKeywords.TextAnchor.ToText);
        Property("baseline-shift", s.BaselineShift, SvgValueFormatter.BaselineShift);
        Property("dominant-baseline", s.DominantBaseline, Identity);
        Property("alignment-baseline", s.AlignmentBaseline, Identity);
        Property("text-decoration", s.TextDecoration, Identity);
        Property("writing-mode", s.WritingMode, Identity);
        Property("direction", s.Direction, Identity);
        Property("white-space", s.WhiteSpace, Identity);

        // Effects
        Property("opacity", s.Opacity, SvgValueFormatter.Number);
        Property("clip-path", s.ClipPath, Reference, "none");
        Property("mask", s.Mask, Reference, "none");
        Property("filter", s.Filter, Reference, "none");
        Property("marker-start", s.MarkerStart, Reference, "none");
        Property("marker-mid", s.MarkerMid, Reference, "none");
        Property("marker-end", s.MarkerEnd, Reference, "none");
        Property("overflow", s.Overflow, SvgKeywords.Overflow.ToText);

        // Colors
        Property("stop-color", s.StopColor, SvgValueFormatter.Color);
        Property("stop-opacity", s.StopOpacity, SvgValueFormatter.Number);
        Property("flood-color", s.FloodColor, SvgValueFormatter.Color);
        Property("flood-opacity", s.FloodOpacity, SvgValueFormatter.Number);
        Property("lighting-color", s.LightingColor, SvgValueFormatter.Color);

        // line-height is a CSS property but not a presentation attribute (SVG 2, Styling), so it is written in style
        if (s.LineHeight.IsSpecified)
        {
            var text = s.LineHeight.Kind switch
            {
                SvgValueKind.Inherit => "inherit",
                SvgValueKind.Initial => "normal",
                _ => SvgValueFormatter.Length(s.LineHeight.Value)
            };
            _xml.WriteAttributeString("style", "line-height:" + text);
        }
    }

    /// <summary>Writes one property when it is specified.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="name">The attribute name.</param>
    /// <param name="value">The specified value.</param>
    /// <param name="format">Formats an explicit value.</param>
    /// <param name="initial">The keyword written for <see cref="SvgValueKind.Initial"/>.</param>
    private void Property<T>(string name, SvgValue<T> value, Func<T, string> format, string initial = "initial")
    {
        switch (value.Kind)
        {
            case SvgValueKind.Inherit:
                _xml.WriteAttributeString(name, "inherit");
                break;
            case SvgValueKind.Initial:
                _xml.WriteAttributeString(name, initial);
                break;
            case SvgValueKind.Value:
                _xml.WriteAttributeString(name, format(value.Value!));
                break;
            case SvgValueKind.CurrentColor:
                _xml.WriteAttributeString(name, "currentColor");
                break;
            default:
                break;
        }
    }

    /// <summary>Returns a keyword unchanged.</summary>
    /// <param name="keyword">The keyword text.</param>
    /// <returns><paramref name="keyword"/>.</returns>
    private static string Identity(string keyword) => keyword;

    /// <summary>Formats a <c>url(#id)</c> reference.</summary>
    /// <typeparam name="T">The kind of element referenced.</typeparam>
    /// <param name="reference">The reference.</param>
    /// <returns>The <c>url()</c> text.</returns>
    private static string Reference<T>(SvgRef<T> reference)
        where T : SvgNode =>
        "url(#" + reference.Id + ")";
}
