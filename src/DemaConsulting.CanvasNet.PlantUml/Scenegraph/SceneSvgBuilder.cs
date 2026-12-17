using System.Numerics;
using System.Xml;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Svg.Model;

namespace DemaConsulting.CanvasNet.PlantUml.Scenegraph;

/// <summary>
///     Builds the typed SVG document of a <see cref="Scene"/>: the same items, in the same order and at the same device
///     positions as <see cref="ScenePainter"/> draws them.
/// </summary>
/// <remarks>
///     <para>
///         <b>One scene, two outputs.</b> The raster painter and this builder read the same scene, the same placement, and
///         the same rules for what is drawn (the bounds of a coordinate, the stroke that is not drawn, the dashes that are
///         drawn solid), so a diagram drawn onto a surface and the same diagram drawn from its SVG have the same shapes at
///         the same pixels. The document is <c>width</c> by <c>height</c> user units (device pixels of the picture) with a
///         matching <c>viewBox</c>; the scene items keep their scene units inside one group whose <c>transform</c> is the
///         placement (omitted when it is the identity), so the numbers of the file are the numbers of the diagram.
///     </para>
///     <para>
///         <b>Paths.</b> A <see cref="ScenePath"/> becomes a <c>path</c> with its fill and its stroke (the width, the dash
///         pattern in scene units, and the miter limit 10 of the painter; the butt caps, miter joins, and nonzero fill
///         rule of the painter are the defaults of SVG), and its role as the
///         class <c>plantuml-{role}</c>. Shapes, arrowheads, and decorations are already paths in the scene, so every
///         shape of every diagram type is a <c>path</c>.
///     </para>
///     <para>
///         <b>Text.</b> A <see cref="SceneText"/> becomes a <c>text</c> element at the start of its line on its baseline
///         (<c>xml:space="preserve"</c>); a line of several runs has one <c>tspan</c> per run with an explicit <c>x</c>,
///         the start the text layout measured, so the layout of the line does not depend on the advances, kerning, or
///         shaping of the consumer. Each run names the font family of its bundled face first, then the usual installed
///         equivalents and the CSS generic family (<see cref="Families"/>), the size, the weight (700 for bold, else 400),
///         the style, and the fill. An underline or a strike is a <c>rect</c> bar of the geometry the painter draws, not
///         a <c>text-decoration</c>, because the position of that decoration is the consumer's choice.
///     </para>
///     <para>
///         <b>What cannot be carried.</b> A character that XML cannot carry (a control character or an unpaired
///         surrogate) is written as U+FFFD and reported as <see cref="PlantUmlDiagnosticCodes.TextMissingGlyph"/>; an
///         item of a kind this builder does not know fails with <see cref="PlantUmlDiagnosticCodes.RenderFailed"/>,
///         never silently. Items that the painter does not draw (a coordinate that is not finite or beyond
///         <see cref="ScenePainter.MaxMagnitude"/> pixels) are not written either.
///     </para>
///     <para>The class is stateless and safe for concurrent use.</para>
/// </remarks>
internal static class SceneSvgBuilder
{
    /// <summary>The weight of bold text.</summary>
    private const float BoldWeight = 700;

    /// <summary>The weight of other text.</summary>
    private const float NormalWeight = 400;

    /// <summary>The miter limit of the painter's strokes (the SVG default is 4).</summary>
    private const float MiterLimit = 10;

    /// <summary>The replacement of a character that XML cannot carry.</summary>
    private const char Replacement = '\uFFFD';

    /// <summary>
    ///     The font families of the sans-serif face (the text layout's default and the face of every unknown family): the
    ///     bundled Liberation Sans, then the fonts with its metrics that ship with the common systems (Arial, Helvetica),
    ///     then the CSS generic family.
    /// </summary>
    internal static readonly EquatableArray<string> SansFamilies = new(["Liberation Sans", "Arial", "Helvetica", "sans-serif"]);

    /// <summary>
    ///     The font families of the serif face: the bundled Liberation Serif, Times New Roman, Times, and the CSS generic
    ///     family.
    /// </summary>
    internal static readonly EquatableArray<string> SerifFamilies = new(["Liberation Serif", "Times New Roman", "Times", "serif"]);

    /// <summary>
    ///     The font families of the monospace face: the bundled Liberation Mono, Courier New, Courier, and the CSS generic
    ///     family.
    /// </summary>
    internal static readonly EquatableArray<string> MonospaceFamilies = new(["Liberation Mono", "Courier New", "Courier", "monospace"]);

    /// <summary>
    ///     Gets the font families written for a PlantUML font family: those of the bundled face that
    ///     <see cref="TextLayout.CssFamily"/> maps it to.
    /// </summary>
    /// <param name="family">The family as PlantUML writes it.</param>
    /// <returns>The families in order of preference, ending with a CSS generic family.</returns>
    public static EquatableArray<string> Families(string family) =>
        TextLayout.CssFamily(family) switch
        {
            "monospace" => MonospaceFamilies,
            "serif" => SerifFamilies,
            _ => SansFamilies,
        };

    /// <summary>
    ///     Builds the SVG document of a scene.
    /// </summary>
    /// <param name="scene">The scene.</param>
    /// <param name="placement">Where the scene goes on the picture; the same one the raster painter would use.</param>
    /// <param name="width">The width of the picture in pixels.</param>
    /// <param name="height">The height of the picture in pixels.</param>
    /// <param name="background">The color of a rectangle that fills the picture first, or null for a transparent picture.</param>
    /// <param name="title">The text alternative of the diagram (the <c>title</c> of the document), or null for none.</param>
    /// <param name="sink">The sink of the reports of the call.</param>
    /// <param name="cancellationToken">The cancellation token of the call.</param>
    /// <returns>The document.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="scene"/> or <paramref name="sink"/> is null.</exception>
    /// <exception cref="OperationCanceledException">Thrown when the token is canceled.</exception>
    /// <exception cref="PlantUmlRenderException">Thrown when the scene holds an item of a kind that has no SVG form.</exception>
    public static SvgDocument Build(
        Scene scene,
        ScenePlacement placement,
        int width,
        int height,
        Rgba32? background,
        string? title,
        PlantUmlReportSink sink,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(sink);
        cancellationToken.ThrowIfCancellationRequested();

        var pool = new SvgStylePool();
        var content = new List<SvgNode>(scene.Items.Count);
        foreach (var item in scene.Items)
        {
            cancellationToken.ThrowIfCancellationRequested();
            switch (item)
            {
                case ScenePath path:
                    AddPath(content, path, placement, pool);
                    break;
                case SceneText text:
                    AddText(content, text, placement, pool, sink);
                    break;
                default:
                    throw new PlantUmlRenderException(
                        PlantUmlDiagnosticCodes.RenderFailed,
                        $"the SVG export cannot draw a scene item of kind {item.GetType().Name}",
                        item.Location,
                        "report the diagram to the CanvasNet project");
            }
        }

        var nodes = new List<SvgNode>(2);
        if (background is { A: > 0 } fill)
        {
            nodes.Add(new SvgRect
            {
                X = SvgLength.User(0),
                Y = SvgLength.User(0),
                Width = SvgLength.User(width),
                Height = SvgLength.User(height),
                Style = pool.Intern(FillStyle(fill)),
            });
        }

        nodes.Add(new SvgGroup
        {
            Transform = PlacementTransform(placement),
            Children = new EquatableArray<SvgNode>([.. content]),
        });

        // The title is text too: a character that XML cannot carry is replaced and reported as in a text line
        var (safeTitle, titleChanged) = XmlSafeText(title ?? string.Empty);
        if (titleChanged)
        {
            sink.Warn(
                PlantUmlDiagnosticCodes.TextMissingGlyph,
                "the title holds a character that SVG cannot carry (a control character or an unpaired surrogate); it is written as U+FFFD",
                default);
        }

        var svg = new SvgRoot
        {
            Width = SvgLength.User(width),
            Height = SvgLength.User(height),
            ViewBox = new SvgViewBox(0, 0, width, height),
            Children = new EquatableArray<SvgNode>([.. nodes]),
            Extras = string.IsNullOrWhiteSpace(safeTitle) ? null : new SvgExtras(Title: safeTitle),
        };
        return new SvgDocument(svg);
    }

    /// <summary>
    ///     Gets the transform that places the scene on the picture, or null for the identity.
    /// </summary>
    /// <param name="placement">The placement.</param>
    /// <returns>The matrix, or null when the scene is drawn as it is.</returns>
    private static Matrix3x2? PlacementTransform(ScenePlacement placement) =>
        placement is { Scale: 1, OffsetX: 0, OffsetY: 0 }
            ? null
            : new Matrix3x2((float)placement.Scale, 0, 0, (float)placement.Scale, (float)placement.OffsetX, (float)placement.OffsetY);

    /// <summary>
    ///     Adds the <c>path</c> of a path item, when the painter would draw anything of it.
    /// </summary>
    /// <param name="nodes">The nodes of the scene group.</param>
    /// <param name="item">The path item.</param>
    /// <param name="placement">The placement.</param>
    /// <param name="pool">The style pool of the document.</param>
    private static void AddPath(List<SvgNode> nodes, ScenePath item, ScenePlacement placement, SvgStylePool pool)
    {
        if (item.Segments.Count == 0 || !ScenePainter.SegmentsBounded(item.Segments, placement))
        {
            return;
        }

        var fill = item.Fill is { A: > 0 } color ? color : (Rgba32?)null;
        var stroke = item.Stroke is { } s && ScenePainter.DeviceStrokeWidth(s, placement.Scale) > 0 ? s : null;
        if (fill is null && stroke is null)
        {
            return;
        }

        var style = new SvgStyle
        {
            Fill = SvgValue<SvgPaint>.Of(fill is { } f ? new SvgPaintColor(f) : SvgPaintNone.Instance),
        };
        if (stroke is not null)
        {
            // Butt caps, miter joins, and the nonzero fill rule are the defaults of SVG and of the painter; only the miter
            // limit differs (the painter's 10 against the 4 of SVG)
            style.Stroke = SvgValue<SvgPaint>.Of(new SvgPaintColor(stroke.Color));
            style.StrokeWidth = SvgValue<SvgLength>.Of(SvgLength.User((float)stroke.Width));
            style.StrokeMiterLimit = SvgValue<float>.Of(MiterLimit);

            // The painter draws a pattern that is too fine or would make too many dashes solid, so the SVG does too
            if (stroke.Dash is { Count: > 0 } dash && ScenePainter.DashFor(stroke, placement.Scale, item.Segments) is not null)
            {
                style.StrokeDashArray = SvgValue<EquatableArray<SvgLength>>.Of(
                    new EquatableArray<SvgLength>([.. dash.Select(d => SvgLength.User((float)d))]));
            }
        }

        nodes.Add(new SvgPath
        {
            Style = pool.Intern(style),
            D = new SvgPathData(Scene.ToPath(item.Segments, 1, 0, 0)),
            Class = RoleClass(item.Role),
        });
    }

    /// <summary>
    ///     Adds the <c>text</c> of a text item and the bars of its underlined or struck runs, when the painter would draw
    ///     anything of it.
    /// </summary>
    /// <param name="nodes">The nodes of the scene group.</param>
    /// <param name="item">The text item.</param>
    /// <param name="placement">The placement.</param>
    /// <param name="pool">The style pool of the document.</param>
    /// <param name="sink">The sink of the reports of the call.</param>
    private static void AddText(List<SvgNode> nodes, SceneText item, ScenePlacement placement, SvgStylePool pool, PlantUmlReportSink sink)
    {
        var scale = placement.Scale;
        var box = item.Box;
        var (x, baseline) = ((item.X * scale) + placement.OffsetX, (item.Baseline * scale) + placement.OffsetY);
        var (left, top) = ((box.X * scale) + placement.OffsetX, (box.Y * scale) + placement.OffsetY);
        var (right, bottom) = ((box.Right * scale) + placement.OffsetX, (box.Bottom * scale) + placement.OffsetY);
        if (item.Runs.Count == 0 || !ScenePainter.IsBounded(x, baseline, left, top, right, bottom))
        {
            return;
        }

        // Each run starts where the run before it ended, at the advance the text layout measured; a run the painter does
        // not draw still takes its advance
        var runs = new List<(SceneTextRun Run, double X)>(item.Runs.Count);
        var runX = item.X;
        foreach (var run in item.Runs)
        {
            var size = run.Font.Size * scale;
            if (run.Text.Length > 0 && (float)size > 0 && ScenePainter.IsBounded(size, run.Width * scale) && run.Color.A > 0)
            {
                runs.Add((run, runX));
            }

            runX += run.Width;
        }

        if (runs.Count == 0)
        {
            return;
        }

        var carried = false;
        var content = new List<SvgNode>(runs.Count);
        foreach (var (run, start) in runs)
        {
            var (text, changed) = XmlSafeText(run.Text);
            carried |= changed;
            content.Add(runs.Count == 1
                ? new SvgTextRun(text)
                : new SvgTspan
                {
                    Style = pool.Intern(TextStyle(run)),
                    Position = At(start, item.Baseline),
                    Content = new EquatableArray<SvgNode>([new SvgTextRun(text)]),
                });
        }

        if (carried)
        {
            sink.Warn(
                PlantUmlDiagnosticCodes.TextMissingGlyph,
                "the text holds a character that SVG cannot carry (a control character or an unpaired surrogate); it is written as U+FFFD",
                item.Location);
        }

        nodes.Add(new SvgText
        {
            Style = runs.Count == 1 ? pool.Intern(TextStyle(runs[0].Run)) : SvgStyle.Empty,
            Space = SvgXmlSpace.Preserve,
            Position = runs.Count == 1 ? At(runs[0].X, item.Baseline) : At(item.X, item.Baseline),
            Content = new EquatableArray<SvgNode>([.. content]),
            Class = RoleClass(item.Role),
        });

        foreach (var (run, start) in runs)
        {
            AddBars(nodes, run, start, item.Baseline, scale, pool);
        }
    }

    /// <summary>
    ///     Adds the bars of an underlined or struck run, as the painter draws them.
    /// </summary>
    /// <param name="nodes">The nodes of the scene group.</param>
    /// <param name="run">The run.</param>
    /// <param name="start">The scene x where the run starts.</param>
    /// <param name="baseline">The scene y of the baseline.</param>
    /// <param name="scale">The scale of the placement, which sets the least thickness of a bar (half a device pixel).</param>
    /// <param name="pool">The style pool of the document.</param>
    private static void AddBars(List<SvgNode> nodes, SceneTextRun run, double start, double baseline, double scale, SvgStylePool pool)
    {
        var size = run.Font.Size;
        var half = Math.Max(0.5 / scale, ScenePainter.BarThickness * size) / 2;
        if (run.Underline)
        {
            nodes.Add(Bar(start, baseline + (ScenePainter.UnderlineOffset * size), half, run, pool));
        }

        if (run.Strike)
        {
            nodes.Add(Bar(start, baseline - (ScenePainter.StrikeOffset * size), half, run, pool));
        }
    }

    /// <summary>
    ///     Builds a bar: a rectangle under a run that is centered on a height.
    /// </summary>
    /// <param name="x">The left edge.</param>
    /// <param name="center">The y of the center.</param>
    /// <param name="half">Half the thickness.</param>
    /// <param name="run">The run, for its advance and color.</param>
    /// <param name="pool">The style pool of the document.</param>
    /// <returns>The rectangle.</returns>
    private static SvgRect Bar(double x, double center, double half, SceneTextRun run, SvgStylePool pool) =>
        new()
        {
            X = SvgLength.User((float)x),
            Y = SvgLength.User((float)(center - half)),
            Width = SvgLength.User((float)run.Width),
            Height = SvgLength.User((float)(2 * half)),
            Style = pool.Intern(FillStyle(run.Color)),
        };

    /// <summary>
    ///     Creates the style of a run of text: the font, the size, the weight, the slant, and the fill.
    /// </summary>
    /// <param name="run">The run.</param>
    /// <returns>The style, not yet interned.</returns>
    private static SvgStyle TextStyle(SceneTextRun run) =>
        new()
        {
            Fill = SvgValue<SvgPaint>.Of(new SvgPaintColor(run.Color)),
            FontFamily = SvgValue<EquatableArray<string>>.Of(Families(run.Font.Family)),
            FontSize = SvgValue<SvgLength>.Of(SvgLength.User((float)run.Font.Size)),
            FontWeight = SvgValue<SvgFontWeight>.Of(new SvgFontWeight(SvgFontWeightKind.Number, run.Font.Bold ? BoldWeight : NormalWeight)),
            FontStyle = SvgValue<SvgFontSlant>.Of(run.Font.Italic ? SvgFontSlant.Italic : SvgFontSlant.Normal),
        };

    /// <summary>
    ///     Creates the style of a shape that is filled with a color and not stroked.
    /// </summary>
    /// <param name="color">The fill color.</param>
    /// <returns>The style, not yet interned.</returns>
    private static SvgStyle FillStyle(Rgba32 color) => new() { Fill = SvgValue<SvgPaint>.Of(new SvgPaintColor(color)) };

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

    /// <summary>
    ///     Gets the class names of a role: <c>plantuml-{role}</c>, with white space replaced.
    /// </summary>
    /// <param name="role">The role of the item.</param>
    /// <returns>One class name.</returns>
    private static EquatableArray<string> RoleClass(string role) =>
        new(["plantuml-" + string.Concat(role.Select(c => char.IsWhiteSpace(c) ? '-' : c))]);

    /// <summary>
    ///     Replaces the characters that XML cannot carry.
    /// </summary>
    /// <param name="text">The text of a run.</param>
    /// <returns>The text that can be written, and whether a character was replaced.</returns>
    private static (string Text, bool Changed) XmlSafeText(string text)
    {
        var builder = new System.Text.StringBuilder(text.Length);
        var changed = false;
        var i = 0;
        while (i < text.Length)
        {
            var c = text[i];
            if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                builder.Append(c).Append(text[i + 1]);
                i += 2;
                continue;
            }

            if (!char.IsSurrogate(c) && XmlConvert.IsXmlChar(c))
            {
                builder.Append(c);
            }
            else
            {
                builder.Append(Replacement);
                changed = true;
            }

            i++;
        }

        return (changed ? builder.ToString() : text, changed);
    }
}
