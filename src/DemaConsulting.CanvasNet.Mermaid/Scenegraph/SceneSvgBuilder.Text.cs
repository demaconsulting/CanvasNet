using System.Numerics;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Fonts;
using DemaConsulting.CanvasNet.Rendering;
using DemaConsulting.CanvasNet.Svg.Model;

namespace DemaConsulting.CanvasNet.Mermaid.Scenegraph;

/// <content>
///     Text: a line of one run is a <c>text</c> with the anchor of the scene, a line of several runs a <c>text</c> with one
///     <c>tspan</c> of an explicit <c>x</c> per run; an underline is a bar path, and a rotated line is a group that turns.
/// </content>
internal sealed partial class SceneSvgBuilder
{
    /// <summary>
    ///     Adds the <c>text</c> of a text item and the bars of its underlined runs, when the painter would draw anything of
    ///     it.
    /// </summary>
    /// <param name="nodes">The nodes of the enclosing group.</param>
    /// <param name="item">The text item.</param>
    /// <param name="placement">The placement.</param>
    private void AddText(List<SvgNode> nodes, SceneText item, ScenePlacement placement)
    {
        // Resolve and measure every run at its scene size (the advance is proportional to the size); a run that cannot be
        // drawn is skipped, as the painter does
        var scale = placement.Scale;
        var runs = new List<(SceneTextRun Run, ResolvedFont Face, float Size, float Width)>(item.Runs.Count);
        var total = 0f;
        float ascent = 0f, descent = 0f;
        foreach (var run in item.Runs)
        {
            var deviceSize = run.Font.Size * scale;
            var size = (float)run.Font.Size;
            if (run.Text.Length == 0 || !((float)deviceSize > 0) || !ScenePainter.IsBounded(deviceSize) || !(size > 0) || !float.IsFinite(size))
            {
                continue;
            }

            var face = _fonts.Resolve(run.Font.Family, run.Font.Bold, run.Font.Italic, out _);
            var metrics = TextRenderer.MeasureText(run.Text, face.Font, size);
            runs.Add((run, face, size, metrics.Width));
            total += metrics.Width;
            ascent = Math.Max(ascent, metrics.Ascent);
            descent = Math.Max(descent, metrics.Descent);
        }

        // The anchor decides where the line starts
        var start = item.Anchor switch
        {
            SceneTextAnchor.Middle => item.X - (total / 2),
            SceneTextAnchor.End => item.X - total,
            _ => item.X,
        };
        var deviceStart = (start * scale) + placement.OffsetX;
        var baseline = (item.Baseline * scale) + placement.OffsetY;
        if (runs.Count == 0 || !ScenePainter.IsBounded(deviceStart, baseline, deviceStart + (total * scale)))
        {
            return;
        }

        // The stroke is drawn when its device width is more than zero
        var strokeWidth = ScenePainter.DeviceStrokeWidth(item.Stroke, scale);
        var stroke = strokeWidth > 0 ? item.Stroke : null;

        // A rotated line turns about its pivot; a pivot, an angle, or a turned box that cannot be drawn ends the line
        Matrix3x2? rotation = null;
        if (item.Rotation is { } turn)
        {
            var pivotX = (turn.CenterX * scale) + placement.OffsetX;
            var pivotY = (turn.CenterY * scale) + placement.OffsetY;
            if (!ScenePainter.IsBounded(pivotX, pivotY) || !double.IsFinite(turn.Angle))
            {
                return;
            }

            var radians = (float)(turn.Angle % 360 * Math.PI / 180);
            var half = stroke is null ? 0 : strokeWidth / 2.0;
            var (left, top, right, bottom) = ScenePainter.Turned(
                Matrix3x2.CreateRotation(radians, new Vector2((float)pivotX, (float)pivotY)),
                deviceStart - half,
                baseline - (ascent * scale) - half,
                deviceStart + (total * scale) + half,
                baseline + (descent * scale) + half);
            if (!ScenePainter.IsBounded(left, top, right, bottom))
            {
                return;
            }

            rotation = Matrix3x2.CreateRotation(radians, new Vector2((float)turn.CenterX, (float)turn.CenterY));
        }

        var content = BuildRuns(item, runs, start, stroke, out var carried);
        if (content.Count == 0)
        {
            return;
        }

        if (carried)
        {
            _sink.Warn(
                MermaidDiagnosticCodes.TextMissingGlyph,
                "the text holds a character that SVG cannot carry (a control character or an unpaired surrogate); it is written as U+FFFD",
                item.Location);
        }

        var parts = new List<SvgNode>(1 + runs.Count);
        parts.Add(new SvgText
        {
            Style = runs.Count == 1 ? _pool.Intern(TextStyle(runs[0].Run, runs[0].Face, stroke, item.Anchor)) : SvgStyle.Empty,
            Space = SvgXmlSpace.Preserve,
            Position = At(item.X, item.Baseline),
            Content = new EquatableArray<SvgNode>([.. content]),
            Class = RoleClass(item.Role),
        });

        // The bars of the underlined runs, each under the advance of its run
        var x = start;
        foreach (var (run, face, size, width) in runs)
        {
            if (run.Underline && run.Color.A > 0)
            {
                parts.Add(new SvgPath
                {
                    Style = _pool.Intern(FillStyle(run.Color)),
                    D = new SvgPathData(ScenePainter.UnderlineBar(face, size, x, item.Baseline, width)),
                    Class = RoleClass(item.Role),
                });
            }

            x += width;
        }

        if (rotation is { } matrixOfLine)
        {
            nodes.Add(new SvgGroup { Transform = matrixOfLine, Children = new EquatableArray<SvgNode>([.. parts]) });
            return;
        }

        nodes.AddRange(parts);
    }

    /// <summary>
    ///     Builds the content of a text element: the characters of a line of one run, or a <c>tspan</c> at the measured start
    ///     of each run that is drawn of a longer line.
    /// </summary>
    /// <param name="item">The text item.</param>
    /// <param name="runs">The runs that can be drawn, with their faces, sizes, and advances.</param>
    /// <param name="start">The scene x where the line starts.</param>
    /// <param name="stroke">The stroke of the line that is drawn, or null.</param>
    /// <param name="carried">Receives whether a character that XML cannot carry was replaced.</param>
    /// <returns>The nodes; empty when no run is visible.</returns>
    private List<SvgNode> BuildRuns(
        SceneText item,
        List<(SceneTextRun Run, ResolvedFont Face, float Size, float Width)> runs,
        double start,
        SceneStroke? stroke,
        out bool carried)
    {
        carried = false;
        var content = new List<SvgNode>(runs.Count);
        var x = start;
        foreach (var (run, face, _, width) in runs)
        {
            // A run with no color and no stroke draws nothing, but it still takes its advance
            if (run.Color.A > 0 || stroke is not null)
            {
                var (text, changed) = XmlSafeText(run.Text);
                carried |= changed;
                content.Add(runs.Count == 1
                    ? new SvgTextRun(text)
                    : new SvgTspan
                    {
                        Style = _pool.Intern(TextStyle(run, face, stroke, SceneTextAnchor.Start)),
                        Position = At(x, item.Baseline),
                        Content = new EquatableArray<SvgNode>([new SvgTextRun(text)]),
                    });
            }

            x += width;
        }

        return content;
    }

    /// <summary>
    ///     Creates the style of a run of text: the font, the size, the weight, the slant, the anchor, the fill, and the
    ///     stroke.
    /// </summary>
    /// <param name="run">The run.</param>
    /// <param name="face">The face the run resolves to.</param>
    /// <param name="stroke">The stroke of the line that is drawn, or null.</param>
    /// <param name="anchor">The anchor of the text element, which is the start for a run with its own <c>x</c>.</param>
    /// <returns>The style, not yet interned.</returns>
    private static SvgStyle TextStyle(SceneTextRun run, ResolvedFont face, SceneStroke? stroke, SceneTextAnchor anchor)
    {
        var style = new SvgStyle
        {
            Fill = SvgValue<SvgPaint>.Of(run.Color.A > 0 ? new SvgPaintColor(run.Color) : SvgPaintNone.Instance),
            FontFamily = SvgValue<EquatableArray<string>>.Of(Families(face.Family)),
            FontSize = SvgValue<SvgLength>.Of(SvgLength.User((float)run.Font.Size)),
            FontWeight = SvgValue<SvgFontWeight>.Of(new SvgFontWeight(SvgFontWeightKind.Number, run.Font.Bold ? BoldWeight : NormalWeight)),
            FontStyle = SvgValue<SvgFontSlant>.Of(run.Font.Italic ? SvgFontSlant.Italic : SvgFontSlant.Normal),
        };
        if (anchor != SceneTextAnchor.Start)
        {
            style.TextAnchor = SvgValue<SvgTextAnchor>.Of(anchor == SceneTextAnchor.Middle ? SvgTextAnchor.Middle : SvgTextAnchor.End);
        }

        if (stroke is not null)
        {
            ApplyStroke(style, stroke);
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
