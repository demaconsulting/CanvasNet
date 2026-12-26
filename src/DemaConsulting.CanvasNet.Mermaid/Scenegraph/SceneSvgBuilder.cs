using System.Numerics;
using System.Xml;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Drawing;
using DemaConsulting.CanvasNet.Svg.Model;
using DemaConsulting.Fonts;

namespace DemaConsulting.CanvasNet.Mermaid.Scenegraph;

/// <summary>
///     Builds the typed SVG document of a <see cref="Scene"/>: the same items, in the same order and at the same device
///     positions as <see cref="ScenePainter"/> draws them.
/// </summary>
/// <remarks>
///     <para>
///         <b>One scene, two outputs.</b> The raster painter and this builder read the same scene, the same placement, and
///         the same rules for what is drawn (the bounds of a coordinate, the stroke that is not drawn, the dashes that are
///         drawn solid, the shadow that is not drawn), so a diagram drawn onto a surface and the same diagram drawn from its
///         SVG have the same shapes at the same pixels. Mermaid has one scene for every diagram type it draws (flowchart,
///         sequence, class, state, entity relationship, pie, gantt, mindmap, packet, and git graph), so this builder is the
///         SVG export of all of them. The document is <c>width</c> by <c>height</c> user units (device pixels of the
///         picture) with a matching <c>viewBox</c>; the scene items keep their scene units inside one group whose
///         <c>transform</c> is the placement (omitted when it is the identity), and a <see cref="SceneGroup"/> is a
///         <c>g</c> with its <c>translate</c>, so the numbers of the file are the numbers of the diagram.
///     </para>
///     <para>
///         <b>Paths.</b> A <see cref="ScenePath"/> becomes a <c>path</c> with its fill and fill rule, and its stroke (the
///         width, the cap, the join, the dash pattern and its offset in scene units; the miter limit 4 of the painter is
///         the default of SVG), and its role as the class <c>mermaid-{role}</c>. A drop shadow becomes an
///         <c>feDropShadow</c> filter on the path, with a region that holds the shape, the moved silhouette, and the reach
///         of the blur (see <c>SceneSvgBuilder.Shadow.cs</c>).
///     </para>
///     <para>
///         <b>Text.</b> A <see cref="SceneText"/> becomes a <c>text</c> element on its baseline
///         (<c>xml:space="preserve"</c>); a line of one run keeps the anchor of the scene as <c>text-anchor</c>, and a line
///         of several runs has one <c>tspan</c> per run with an explicit <c>x</c>, the start that the measured advances of
///         the runs give, so the layout of the line does not depend on the advances, kerning, or shaping of the consumer.
///         Each run names the font family of its face first, then the usual installed equivalents and the CSS
///         generic family (<see cref="Families"/>), the size, the weight (700 for bold, else 400), the style, and the fill;
///         the stroke of a line is the stroke of its runs. A rotated line is a <c>g</c> with the rotation about the
///         pivot of the scene. An underline is a bar path of the geometry the painter draws, not a
///         <c>text-decoration</c>, because the position of that decoration is the consumer's choice.
///     </para>
///     <para>
///         <b>Pictures.</b> A <see cref="SceneImage"/> becomes an <c>image</c> in its box (not preserving the aspect ratio,
///         as Mermaid's own) with its opacity, whose <c>href</c> is a PNG <c>data:</c> URI of the picture the loader of the
///         scene gives for the device size of the box, so the file holds the picture. The pixels of the pictures are
///         charged to the limit of painted pixels, and a picture that cannot be loaded is reported as
///         <see cref="MermaidDiagnosticCodes.ImageUnresolved"/> and not written.
///     </para>
///     <para>
///         <b>What cannot be carried.</b> A character that XML cannot carry (a control character or an unpaired
///         surrogate) is written as U+FFFD and reported as <see cref="MermaidDiagnosticCodes.TextMissingGlyph"/>; an item
///         of a kind this builder does not know fails with <see cref="MermaidDiagnosticCodes.RenderFailed"/>, never
///         silently. Items that the painter does not draw (a coordinate that is not finite or beyond
///         <see cref="ScenePainter.MaxMagnitude"/> pixels) are not written either.
///     </para>
///     <para>The builder belongs to one build on one thread.</para>
/// </remarks>
internal sealed partial class SceneSvgBuilder
{
    /// <summary>The replacement of a character that XML cannot carry.</summary>
    private const char Replacement = '\uFFFD';

    /// <summary>
    ///     The font families of the sans-serif face (Mermaid's default stack resolves to it): Liberation Sans,
    ///     then the fonts with its metrics that ship with the common systems (Arial, Helvetica), then the CSS generic
    ///     family.
    /// </summary>
    internal static readonly IReadOnlyList<string> SansFamilies = ["Liberation Sans", "Arial", "Helvetica", "sans-serif"];

    /// <summary>
    ///     The font families of the serif face: Liberation Serif, Times New Roman, Times, and the CSS generic
    ///     family.
    /// </summary>
    internal static readonly IReadOnlyList<string> SerifFamilies = ["Liberation Serif", "Times New Roman", "Times", "serif"];

    /// <summary>
    ///     The font families of the monospace face: Liberation Mono, Courier New, Courier, and the CSS generic
    ///     family.
    /// </summary>
    internal static readonly IReadOnlyList<string> MonospaceFamilies = ["Liberation Mono", "Courier New", "Courier", "monospace"];

    /// <summary>
    ///     The font families of the Noto Sans face (a family list that names Noto Sans resolves to it): Noto Sans, then
    ///     the sans-serif families.
    /// </summary>
    internal static readonly IReadOnlyList<string> NotoSansFamilies = ["Noto Sans", .. SansFamilies];

    /// <summary>
    ///     The font families of the Montserrat face (a family list that names Montserrat resolves to it): Montserrat, then
    ///     the sans-serif families, so that a reader of the SVG with Montserrat draws the weight that was drawn.
    /// </summary>
    internal static readonly IReadOnlyList<string> MontserratFamilies = ["Montserrat", .. SansFamilies];

    /// <summary>The filters of the drop shadows by what makes them equal.</summary>
    private readonly Dictionary<ShadowKey, SvgFilter> _filters = [];

    /// <summary>The filters of the drop shadows, in the order they were first needed.</summary>
    private readonly List<SvgFilter> _filterNodes = [];

    /// <summary>The font resolver of the call, shared with the label measurement.</summary>
    private readonly FontResolver _fonts;

    /// <summary>The loader of pictures, or null when the scene has none.</summary>
    private readonly ISceneImageLoader? _images;

    /// <summary>The most picture pixels the document may embed.</summary>
    private readonly long _maxEmbeddedPixels;

    /// <summary>The sink of the reports of the call.</summary>
    private readonly MermaidReportSink _sink;

    /// <summary>The token of the call.</summary>
    private readonly CancellationToken _cancellationToken;

    /// <summary>The picture pixels embedded so far.</summary>
    private long _embedded;

    /// <summary>
    ///     Initializes a builder.
    /// </summary>
    /// <param name="scene">The scene, for its picture loader.</param>
    /// <param name="fonts">The font resolver of the call.</param>
    /// <param name="maxEmbeddedPixels">The most picture pixels the document may embed.</param>
    /// <param name="sink">The sink of the reports of the call.</param>
    /// <param name="cancellationToken">The cancellation token of the call.</param>
    private SceneSvgBuilder(Scene scene, FontResolver fonts, long maxEmbeddedPixels, MermaidReportSink sink, CancellationToken cancellationToken)
    {
        _images = scene.Images;
        _fonts = fonts;
        _maxEmbeddedPixels = maxEmbeddedPixels;
        _sink = sink;
        _cancellationToken = cancellationToken;
    }

    /// <summary>
    ///     Gets the font families written for a resolved face: those of the face (a Liberation face or Noto Sans) and its
    ///     installed equivalents.
    /// </summary>
    /// <param name="family">The family of the resolved face (<see cref="ResolvedFont.Family"/>).</param>
    /// <returns>The families in order of preference, ending with a CSS generic family.</returns>
    public static IReadOnlyList<string> Families(string family) =>
        family switch
        {
            "Liberation Mono" => MonospaceFamilies,
            "Liberation Serif" => SerifFamilies,
            "Noto Sans" => NotoSansFamilies,
            "Montserrat" => MontserratFamilies,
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
    /// <param name="fonts">The font resolver of the call, which measures the runs of text.</param>
    /// <param name="maxEmbeddedPixels">The most picture pixels the document may embed (<see cref="MermaidLimits.MaxPaintedPixels"/>).</param>
    /// <param name="sink">The sink of the reports of the call.</param>
    /// <param name="cancellationToken">The cancellation token of the call.</param>
    /// <returns>The document.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="scene"/>, <paramref name="fonts"/> or <paramref name="sink"/> is null.</exception>
    /// <exception cref="OperationCanceledException">Thrown when the token is canceled.</exception>
    /// <exception cref="MermaidRenderException">Thrown when the scene holds an item of a kind that has no SVG form, or the pictures pass the limit.</exception>
    public static SvgDocument Build(
        Scene scene,
        ScenePlacement placement,
        int width,
        int height,
        Rgba32? background,
        string? title,
        FontResolver fonts,
        long maxEmbeddedPixels,
        MermaidReportSink sink,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(fonts);
        ArgumentNullException.ThrowIfNull(sink);
        cancellationToken.ThrowIfCancellationRequested();
        return new SceneSvgBuilder(scene, fonts, maxEmbeddedPixels, sink, cancellationToken).BuildDocument(scene, placement, width, height, background, title);
    }

    /// <summary>
    ///     Builds the document: the filters, the background, and the scene under the placement.
    /// </summary>
    /// <param name="scene">The scene.</param>
    /// <param name="placement">The placement.</param>
    /// <param name="width">The width of the picture.</param>
    /// <param name="height">The height of the picture.</param>
    /// <param name="background">The background, or null.</param>
    /// <param name="title">The title, or null.</param>
    /// <returns>The document.</returns>
    private SvgDocument BuildDocument(Scene scene, ScenePlacement placement, int width, int height, Rgba32? background, string? title)
    {
        var content = new List<SvgNode>(scene.Items.Count);
        AddItems(content, scene.Items, placement);

        var nodes = new List<SvgNode>(3);
        if (_filterNodes.Count > 0)
        {
            nodes.Add(new SvgDefs { Children = _filterNodes });
        }

        if (background is { A: > 0 } fill)
        {
            nodes.Add(new SvgRect
            {
                X = SvgLength.User(0),
                Y = SvgLength.User(0),
                Width = SvgLength.User(width),
                Height = SvgLength.User(height),
                Style = SvgFactory.Share(FillStyle(fill)),
            });
        }

        nodes.Add(new SvgGroup
        {
            Transform = PlacementTransform(placement),
            Children = content,
        });

        // The title is text too: a character that XML cannot carry is replaced and reported as in a text line
        var (safeTitle, titleChanged) = XmlSafeText(title ?? string.Empty);
        if (titleChanged)
        {
            _sink.Warn(
                MermaidDiagnosticCodes.TextMissingGlyph,
                "the title holds a character that SVG cannot carry (a control character or an unpaired surrogate); it is written as U+FFFD",
                default);
        }

        var svg = new SvgRoot
        {
            Width = SvgLength.User(width),
            Height = SvgLength.User(height),
            ViewBox = new SvgViewBox(0, 0, width, height),
            Children = nodes,
            Title = string.IsNullOrWhiteSpace(safeTitle) ? null : safeTitle,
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
    ///     Adds the nodes of items, in order.
    /// </summary>
    /// <param name="nodes">The nodes of the enclosing group.</param>
    /// <param name="items">The items.</param>
    /// <param name="placement">The placement, with the translations of the enclosing groups applied (the device position of the group).</param>
    /// <exception cref="MermaidRenderException">Thrown for an item of a kind that has no SVG form.</exception>
    private void AddItems(List<SvgNode> nodes, IReadOnlyList<SceneItem> items, ScenePlacement placement)
    {
        foreach (var item in items)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            switch (item)
            {
                case SceneGroup group:
                    AddGroup(nodes, group, placement);
                    break;
                case ScenePath path:
                    AddPath(nodes, path, placement);
                    break;
                case SceneText text:
                    AddText(nodes, text, placement);
                    break;
                case SceneImage image:
                    AddImage(nodes, image, placement);
                    break;
                default:
                    throw new MermaidRenderException(
                        MermaidDiagnosticCodes.RenderFailed,
                        $"the SVG export cannot draw a scene item of kind {item.GetType().Name}",
                        item.Location,
                        "report the diagram to the CanvasNet project");
            }
        }
    }

    /// <summary>
    ///     Adds a <c>g</c> with the translation of a group, when the painter would draw its children.
    /// </summary>
    /// <param name="nodes">The nodes of the enclosing group.</param>
    /// <param name="group">The group.</param>
    /// <param name="placement">The placement of the enclosing group.</param>
    private void AddGroup(List<SvgNode> nodes, SceneGroup group, ScenePlacement placement)
    {
        var inner = placement with
        {
            OffsetX = placement.OffsetX + (group.OffsetX * placement.Scale),
            OffsetY = placement.OffsetY + (group.OffsetY * placement.Scale),
        };
        if (!ScenePainter.IsBounded(inner.OffsetX, inner.OffsetY))
        {
            return;
        }

        var children = new List<SvgNode>(group.Children.Count);
        AddItems(children, group.Children, inner);
        if (children.Count == 0)
        {
            return;
        }

        nodes.Add(new SvgGroup
        {
            Transform = group is { OffsetX: 0, OffsetY: 0 } ? null : Matrix3x2.CreateTranslation((float)group.OffsetX, (float)group.OffsetY),
            Children = children,
            Class = RoleClass(group.Role),
        });
    }

    /// <summary>
    ///     Adds the <c>path</c> of a path item, when the painter would draw anything of it.
    /// </summary>
    /// <param name="nodes">The nodes of the enclosing group.</param>
    /// <param name="item">The path item.</param>
    /// <param name="placement">The placement.</param>
    private void AddPath(List<SvgNode> nodes, ScenePath item, ScenePlacement placement)
    {
        if (item.Segments.Count == 0 || !ScenePainter.SegmentsBounded(item.Segments, placement))
        {
            return;
        }

        var geometry = Scene.ToPath(item.Segments, 1, 0, 0);
        var bounds = geometry.GetBounds();
        if (bounds.IsEmpty)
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
        if (fill is not null && item.FillRule == FillRule.EvenOdd)
        {
            style = style with { FillRule = SvgFillRule.EvenOdd };
        }

        if (stroke is not null)
        {
            style = ApplyStroke(style, stroke);

            // The painter draws a pattern that is too fine or would make too many dashes solid, so the SVG does too
            if (stroke.Dash is { Count: > 0 } dash && ScenePainter.DashFor(stroke, placement.Scale, item.Segments, out var deviceOffset) is not null)
            {
                style = style with { StrokeDashArray = SvgValue<IReadOnlyList<SvgLength>>.Of([.. dash.Select(d => SvgLength.User((float)d))]) };
                if (deviceOffset != 0)
                {
                    style = style with { StrokeDashOffset = SvgLength.User((float)(deviceOffset / placement.Scale)) };
                }
            }
        }

        if (item.Shadow is { } shadow && ShadowFilter(shadow, bounds, stroke, placement) is { } filter)
        {
            style = style with { Filter = filter };
        }

        nodes.Add(new SvgPath
        {
            Style = SvgFactory.Share(style),
            D = SvgPathData.FromPath(geometry),
            Class = RoleClass(item.Role),
        });
    }

    /// <summary>
    ///     Sets the stroke properties of a style: the paint, the width, and the cap and join where they are not the
    ///     defaults of SVG (the butt cap and the miter join, also the defaults of the scene).
    /// </summary>
    /// <param name="style">The style being built.</param>
    /// <param name="stroke">The stroke.</param>
    /// <returns>The style with the stroke properties.</returns>
    private static SvgStyle ApplyStroke(SvgStyle style, SceneStroke stroke)
    {
        style = style with
        {
            Stroke = SvgValue<SvgPaint>.Of(new SvgPaintColor(stroke.Color)),
            StrokeWidth = SvgLength.User((float)stroke.Width),
        };
        if (stroke.Cap != LineCap.Butt)
        {
            style = style with { StrokeLineCap = stroke.Cap == LineCap.Round ? SvgLineCap.Round : SvgLineCap.Square };
        }

        if (stroke.Join != LineJoin.Miter)
        {
            style = style with { StrokeLineJoin = stroke.Join == LineJoin.Round ? SvgLineJoin.Round : SvgLineJoin.Bevel };
        }

        return style;
    }

    /// <summary>
    ///     Creates the style of a shape that is filled with a color and not stroked.
    /// </summary>
    /// <param name="color">The fill color.</param>
    /// <returns>The style, not yet interned.</returns>
    private static SvgStyle FillStyle(Rgba32 color) => new() { Fill = SvgValue<SvgPaint>.Of(new SvgPaintColor(color)) };

    /// <summary>
    ///     Gets the class names of a role: <c>mermaid-{role}</c>, with white space replaced and the characters that XML
    ///     cannot carry replaced.
    /// </summary>
    /// <param name="role">The role of the item.</param>
    /// <returns>One class name.</returns>
    private static IReadOnlyList<string> RoleClass(string role) =>
        ["mermaid-" + XmlSafeText(string.Concat(role.Select(c => char.IsWhiteSpace(c) ? '-' : c))).Text];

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
