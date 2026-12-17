// Portions derived from Vega (BSD-3-Clause); see third-party/README.md
using System.Numerics;
using System.Xml;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Fonts;
using DemaConsulting.CanvasNet.Svg.Model;
using DemaConsulting.CanvasNet.VegaLite.Guides;
using Path = DemaConsulting.CanvasNet.Geometry.Path;

namespace DemaConsulting.CanvasNet.VegaLite.Scenegraph;

/// <summary>
///     Builds the typed SVG document of a <see cref="Scene"/>: the same items, in the same order and at the same positions as
///     <see cref="ScenePainter"/> draws them.
/// </summary>
/// <remarks>
///     <para>
///         <b>One scene, two outputs.</b> The raster painter and this builder read the same scene, the same placement, and the
///         same rules for what is drawn (the bounds of a coordinate, the stroke that is not drawn, the dashes that are drawn
///         solid, the gradient that cannot be used, the text that is not visible), so a chart drawn onto a surface and the same
///         chart drawn from its SVG have the same shapes at the same pixels. The geometry is made by the code of the painter
///         (<see cref="ScenePainter.SegmentsPath"/>, <see cref="ScenePainter.SymbolPath"/>, <see cref="ArcGeometry.Build"/>,
///         <see cref="ScenePainter.TrailPath"/>), so a curve, a symbol, or a slice is the same outline in both. The document is
///         <c>width</c> by <c>height</c> user units (device pixels of the picture) with a matching <c>viewBox</c>; the scene
///         items keep their scene units inside one group whose <c>transform</c> is the placement (omitted when it is the
///         identity), and a <see cref="SceneGroup"/> is a <c>g</c> with its <c>translate</c>, so the numbers of the file are
///         the numbers of the chart. The background of the scene is a rectangle of the size of the picture.
///     </para>
///     <para>
///         <b>Items.</b> A <see cref="SceneRect"/> is a <c>rect</c> (a <c>path</c> when its corners have their own radii), a
///         <see cref="SceneRule"/> a <c>line</c>, a <see cref="ScenePath"/> a <c>polyline</c> or <c>polygon</c> (a <c>path</c>
///         for drawing commands), a <see cref="SceneArc"/> a <c>path</c> translated to its center, a <see cref="SceneTrail"/>
///         one <c>path</c> of all its capsules, and a <see cref="SceneSymbol"/> a <c>circle</c> or a <c>path</c> placed by its
///         position and rotation. The fill, the stroke (the width, the cap, the join, the miter limit, the dash pattern and
///         its offset in scene units), and the opacities become the presentation attributes of the element; the opacity of the
///         item is folded into the alpha of the paints, as the painter does, so a group's opacity applies to its own
///         background and not to its children. Each item has the role as its class, <c>vl-{role}</c>.
///     </para>
///     <para>
///         <b>Groups, clips, and backgrounds.</b> A group is a <c>g</c> with its <c>translate</c>; its background (a filled or
///         stroked box, offset as Vega offsets a stroked group) comes first, then its children, which a group with a clip
///         draws inside a <c>g</c> whose <c>clip-path</c> is a <c>clipPath</c> of the clip rectangle (one <c>clipPath</c> for
///         every distinct rectangle, in <c>defs</c>). As in the painter, the corner radius of a clip is not applied, and a clip
///         that has no area hides the children.
///     </para>
///     <para>
///         <b>Gradients.</b> A <see cref="SceneGradient"/> becomes a <c>linearGradient</c> in <c>defs</c> in the user space of
///         the item, with its start and end placed on the bounding box of the item's geometry as the painter places them (so
///         the vector is exact, and it is the same for a box with no width), and its stops with the opacity of the fill folded
///         into <c>stop-opacity</c>. A gradient that cannot be used (no usable stop, geometry that is not finite) falls back to
///         the solid fill, as in the painter; equal gradients share one element.
///     </para>
///     <para>
///         <b>Text.</b> Each line of a <see cref="SceneText"/>, trimmed and truncated to its limit as the painter draws it, is a
///         <c>text</c> element on its baseline (<c>xml:space="preserve"</c>) with the anchor of the scene as
///         <c>text-anchor</c>; a rotated item is a <c>g</c> that rotates about the position of the item. The family names the
///         bundled face first, then the usual installed equivalents and the CSS generic family (<see cref="Families"/>), the
///         size, the weight (700 for bold, else 400), the style, and the fill; a stroke on text is not drawn, as in the painter.
///         See <c>SceneSvgBuilder.Text.cs</c>.
///     </para>
///     <para>
///         <b>Pictures.</b> A <see cref="SceneImage"/> becomes an <c>image</c> in the box the painter draws the picture in,
///         whose <c>href</c> is a PNG <c>data:</c> URI of the picture the resolver gave, so the file holds the picture. See
///         <c>SceneSvgBuilder.Images.cs</c>.
///     </para>
///     <para>
///         <b>What cannot be carried.</b> A character that XML cannot carry (a control character or an unpaired surrogate) is
///         written as U+FFFD and reported as <c>vl-text-missing-glyph</c>; an item of a kind this builder does not know fails
///         with a <see cref="VegaLiteRenderException"/>, never silently; a picture that cannot be written passes the limit of
///         painted pixels or is reported as unresolved. Items that the painter does not draw (a coordinate that is not finite or
///         beyond <see cref="ScenePainter.MaxMagnitude"/> pixels where the painter has that bound, a paint that is not
///         visible) are not written either, and a number that is not finite as a single is never written.
///     </para>
///     <para>The builder belongs to one build on one thread.</para>
/// </remarks>
internal sealed partial class SceneSvgBuilder
{
    /// <summary>The weight of bold text.</summary>
    private const float BoldWeight = 700;

    /// <summary>The weight of other text.</summary>
    private const float NormalWeight = 400;

    /// <summary>The replacement of a character that XML cannot carry.</summary>
    private const char Replacement = '\uFFFD';

    /// <summary>The miter limit of SVG, which is also the default of the scene (an item without one has 4).</summary>
    private const float DefaultMiterLimit = 4;

    /// <summary>
    ///     The font families of the sans-serif face (the default of Vega-Lite): the bundled Liberation Sans, then the fonts with its
    ///     metrics that ship with the common systems (Arial, Helvetica), then the CSS generic family.
    /// </summary>
    internal static readonly EquatableArray<string> SansFamilies = new(["Liberation Sans", "Arial", "Helvetica", "sans-serif"]);

    /// <summary>The font families of the serif face: the bundled Liberation Serif, Times New Roman, Times, and the CSS generic family.</summary>
    internal static readonly EquatableArray<string> SerifFamilies = new(["Liberation Serif", "Times New Roman", "Times", "serif"]);

    /// <summary>The font families of the monospace face: the bundled Liberation Mono, Courier New, Courier, and the CSS generic family.</summary>
    internal static readonly EquatableArray<string> MonospaceFamilies = new(["Liberation Mono", "Courier New", "Courier", "monospace"]);

    /// <summary>The pool that interns the styles of the document.</summary>
    private readonly SvgStylePool _pool = new();

    /// <summary>The clip paths of the document by their rectangle.</summary>
    private readonly Dictionary<ClipKey, SvgClipPath> _clips = [];

    /// <summary>The gradients of the document by what makes them equal.</summary>
    private readonly Dictionary<GradientKey, SvgLinearGradient> _gradients = [];

    /// <summary>The clip paths and gradients, in the order they were first needed.</summary>
    private readonly List<SvgNode> _definitions = [];

    /// <summary>The text measurer of the render, which resolves the fonts of the runs.</summary>
    private readonly TextMeasurer _measurer;

    /// <summary>The loader of pictures, or null when the chart has no resolver.</summary>
    private readonly SceneImageSource? _images;

    /// <summary>The most picture pixels the document may embed.</summary>
    private readonly long _maxEmbeddedPixels;

    /// <summary>The sink of the reports of the render.</summary>
    private readonly VegaLiteReportSink _sink;

    /// <summary>The token of the render.</summary>
    private readonly CancellationToken _cancellationToken;

    /// <summary>The uniform scale of the placement as the painter uses it, which decides what is drawn.</summary>
    private readonly float _scale;

    /// <summary>The picture pixels embedded so far.</summary>
    private long _embedded;

    /// <summary>The characters of the data URIs written so far.</summary>
    private long _embeddedCharacters;

    /// <summary>The encoded pictures by the surface they came from, so that a picture drawn again is encoded once.</summary>
    private readonly Dictionary<Surface, string> _encoded = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    ///     Initializes a builder.
    /// </summary>
    /// <param name="measurer">The text measurer of the render.</param>
    /// <param name="images">The loader of pictures, or null for none.</param>
    /// <param name="maxEmbeddedPixels">The most picture pixels the document may embed.</param>
    /// <param name="sink">The sink of the reports of the render.</param>
    /// <param name="scale">The scale of the placement as the painter uses it.</param>
    /// <param name="cancellationToken">The cancellation token of the render.</param>
    private SceneSvgBuilder(TextMeasurer measurer, SceneImageSource? images, long maxEmbeddedPixels, VegaLiteReportSink sink, float scale, CancellationToken cancellationToken)
    {
        _measurer = measurer;
        _images = images;
        _maxEmbeddedPixels = maxEmbeddedPixels;
        _sink = sink;
        _scale = scale;
        _cancellationToken = cancellationToken;
    }

    /// <summary>
    ///     Gets the font families written for a resolved face: those of the bundled face and its installed equivalents; for a face
    ///     that is not a bundled one (a font of a directory the caller named, or an installed font) its own family first.
    /// </summary>
    /// <param name="face">The face the font request resolved to.</param>
    /// <returns>The families in order of preference, ending with a CSS generic family.</returns>
    public static EquatableArray<string> Families(ResolvedFont face)
    {
        if (face.Source != FontSource.Bundled)
        {
            return new EquatableArray<string>([face.Family, .. SansFamilies]);
        }

        return face.Family switch
        {
            "Liberation Mono" => MonospaceFamilies,
            "Liberation Serif" => SerifFamilies,
            _ => SansFamilies,
        };
    }

    /// <summary>
    ///     Builds the SVG document of a scene.
    /// </summary>
    /// <param name="scene">The scene.</param>
    /// <param name="placement">Where the scene goes on the picture; the same one the raster painter would use.</param>
    /// <param name="width">The width of the picture in pixels.</param>
    /// <param name="height">The height of the picture in pixels.</param>
    /// <param name="title">The text alternative of the chart (the <c>title</c> of the document), or null for none.</param>
    /// <param name="measurer">The text measurer of the render, which resolves the fonts of the text.</param>
    /// <param name="images">The loader of the pictures of the image marks, or null when the chart has no resolver (the pictures are then not drawn, as for pixels).</param>
    /// <param name="maxEmbeddedPixels">The most picture pixels the document may embed (<see cref="VegaLiteLimits.MaxPaintedPixels"/>).</param>
    /// <param name="sink">The sink of the reports of the render.</param>
    /// <param name="cancellationToken">The cancellation token of the render.</param>
    /// <returns>The document.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="scene"/>, <paramref name="measurer"/> or <paramref name="sink"/> is null.</exception>
    /// <exception cref="OperationCanceledException">Thrown when the token is canceled.</exception>
    /// <exception cref="VegaLiteRenderException">Thrown when the scene holds an item of a kind that has no SVG form, or the pictures pass the limit.</exception>
    public static SvgDocument Build(
        Scene scene,
        ScenePlacement placement,
        int width,
        int height,
        string? title,
        TextMeasurer measurer,
        SceneImageSource? images,
        long maxEmbeddedPixels,
        VegaLiteReportSink sink,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(measurer);
        ArgumentNullException.ThrowIfNull(sink);
        cancellationToken.ThrowIfCancellationRequested();
        return new SceneSvgBuilder(measurer, images, maxEmbeddedPixels, sink, placement.PaintScale, cancellationToken)
            .BuildDocument(scene, placement, width, height, title);
    }

    /// <summary>
    ///     Builds the document: the definitions, the background, and the scene under the placement.
    /// </summary>
    /// <param name="scene">The scene.</param>
    /// <param name="placement">The placement.</param>
    /// <param name="width">The width of the picture.</param>
    /// <param name="height">The height of the picture.</param>
    /// <param name="title">The title, or null.</param>
    /// <returns>The document.</returns>
    private SvgDocument BuildDocument(Scene scene, ScenePlacement placement, int width, int height, string? title)
    {
        var content = new List<SvgNode>(1);
        AddGroup(content, scene.Root, default);

        var nodes = new List<SvgNode>(3);
        if (_definitions.Count > 0)
        {
            nodes.Add(new SvgDefs { Children = new EquatableArray<SvgNode>([.. _definitions]) });
        }

        // The painter clears the surface with the background; a background that is not a color, or has no alpha, leaves it transparent
        if (CssColor.TryParse(scene.Background, out var background) && background.A > 0)
        {
            nodes.Add(new SvgRect
            {
                X = SvgLength.User(0),
                Y = SvgLength.User(0),
                Width = SvgLength.User(width),
                Height = SvgLength.User(height),
                Style = _pool.Intern(new SvgStyle { Fill = SvgValue<SvgPaint>.Of(new SvgPaintColor(background)) }),
                Class = RoleClass("background"),
            });
        }

        nodes.Add(new SvgGroup
        {
            Transform = PlacementTransform(placement),
            Children = new EquatableArray<SvgNode>([.. content]),
        });

        // The title is text too: a character that XML cannot carry is replaced and reported as in a line of text
        var (safeTitle, titleChanged) = XmlSafeText(title ?? string.Empty);
        if (titleChanged)
        {
            _sink.Warn(
                "vl-text-missing-glyph: the title holds a character that SVG cannot carry (a control character or an unpaired surrogate); it is written as U+FFFD",
                default,
                "svg-title");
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
            : new Matrix3x2(placement.PaintScale, 0, 0, placement.PaintScale, (float)placement.OffsetX, (float)placement.OffsetY);

    /// <summary>
    ///     Adds the nodes of the children of a group, in order.
    /// </summary>
    /// <param name="nodes">The nodes of the enclosing group.</param>
    /// <param name="items">The items.</param>
    /// <param name="location">The location of the nearest enclosing group that has one, for what the items report.</param>
    /// <exception cref="VegaLiteRenderException">Thrown for an item of a kind that has no SVG form.</exception>
    private void AddItems(List<SvgNode> nodes, IReadOnlyList<SceneItem> items, VegaLiteLocation location)
    {
        foreach (var item in items)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            switch (item)
            {
                case SceneGroup group:
                    AddGroup(nodes, group, location);
                    break;
                case SceneRect rect:
                    AddRect(nodes, rect);
                    break;
                case SceneRule rule:
                    AddRule(nodes, rule);
                    break;
                case ScenePath path:
                    AddPath(nodes, path);
                    break;
                case SceneArc arc:
                    AddArc(nodes, arc);
                    break;
                case SceneTrail trail:
                    AddTrail(nodes, trail);
                    break;
                case SceneSymbol symbol:
                    AddSymbol(nodes, symbol);
                    break;
                case SceneText text:
                    AddText(nodes, text);
                    break;
                case SceneImage image:
                    AddImage(nodes, image, location);
                    break;
                default:
                    throw new VegaLiteRenderException(
                        $"the SVG export cannot draw a scene item of kind {item.GetType().Name}; report the chart to the CanvasNet project",
                        item.Source.IsKnown ? item.Source : location);
            }
        }
    }

    /// <summary>
    ///     Adds a <c>g</c> with the translation of a group: its background, then its children (inside the clip when it has one).
    /// </summary>
    /// <param name="nodes">The nodes of the enclosing group.</param>
    /// <param name="group">The group.</param>
    /// <param name="parent">The location of the enclosing group.</param>
    private void AddGroup(List<SvgNode> nodes, SceneGroup group, VegaLiteLocation parent)
    {
        if (!ScenePainter.IsBoundedAt(_scale, group.X, group.Y))
        {
            return;
        }

        var location = group.Source.IsKnown ? group.Source : parent;
        var children = new List<SvgNode>(group.Children.Count + 1);
        AddGroupBackground(children, group);
        if (group.Clip is { } clip)
        {
            // A clip that has no area, or is not a number, hides the children
            if (ClipPathOf(clip) is { } reference)
            {
                var inner = new List<SvgNode>(group.Children.Count);
                AddItems(inner, group.Children, location);
                if (inner.Count > 0)
                {
                    children.Add(new SvgGroup
                    {
                        Style = _pool.Intern(new SvgStyle { ClipPath = SvgValue<SvgRef<SvgClipPath>>.Of(reference) }),
                        Children = new EquatableArray<SvgNode>([.. inner]),
                    });
                }
            }
        }
        else
        {
            AddItems(children, group.Children, location);
        }

        if (children.Count == 0)
        {
            return;
        }

        nodes.Add(new SvgGroup
        {
            Transform = group is { X: 0, Y: 0 } ? null : Matrix3x2.CreateTranslation((float)group.X, (float)group.Y),
            Children = new EquatableArray<SvgNode>([.. children]),
            Class = RoleClass(group.Role),
        });
    }

    /// <summary>
    ///     Adds the background of a group: its box, filled and stroked, offset as Vega offsets a stroked group.
    /// </summary>
    /// <param name="nodes">The nodes of the group.</param>
    /// <param name="group">The group.</param>
    private void AddGroupBackground(List<SvgNode> nodes, SceneGroup group)
    {
        var hasStroke = !CssPaint.IsNone(group.Stroke);
        if ((CssPaint.IsNone(group.Fill) && group.FillGradient is null && !hasStroke) || group.Opacity <= 0)
        {
            return;
        }

        // Vega offsets a stroked group so that a one-pixel stroke covers whole pixels
        var strokeWidth = group.StrokeWidth ?? 1;
        var offset = group.StrokeOffset ?? (hasStroke && strokeWidth > 0.5 && strokeWidth < 1.5 ? 0.5 - Math.Abs(strokeWidth - 1) : 0);
        AddBox(nodes, group, offset, offset, group.Width, group.Height, group.CornerRadius, RoleClass(group.Role + "-background"));
    }

    /// <summary>
    ///     Gets the reference to the clip path of a clip rectangle, creating the <c>clipPath</c> when no other group has the same one.
    /// </summary>
    /// <param name="clip">The clip rectangle in the coordinates of the group.</param>
    /// <returns>The reference; null for a clip that has no area or is not a number, which hides what it clips.</returns>
    private SvgRef<SvgClipPath>? ClipPathOf(SceneClip clip)
    {
        if (!IsFinite(clip.X, clip.Y, clip.Width, clip.Height) || clip.Width <= 0 || clip.Height <= 0)
        {
            return null;
        }

        // A clip beyond the largest drawable coordinate covers the surface just the same inside it, so its edges are held within
        var limit = ScenePainter.MaxMagnitude / Math.Max(_scale, 1e-3f);
        var left = Math.Clamp(clip.X, -limit, limit);
        var top = Math.Clamp(clip.Y, -limit, limit);
        var right = Math.Clamp(clip.X + clip.Width, -limit, limit);
        var bottom = Math.Clamp(clip.Y + clip.Height, -limit, limit);
        var key = new ClipKey((float)left, (float)top, (float)(right - left), (float)(bottom - top));
        if (!float.IsFinite(key.X) || !float.IsFinite(key.Y) || !(key.Width > 0) || !(key.Height > 0))
        {
            return null;
        }

        if (!_clips.TryGetValue(key, out var path))
        {
            path = new SvgClipPath
            {
                Id = "vl-clip-" + (_clips.Count + 1).ToString(System.Globalization.CultureInfo.InvariantCulture),
                Children = new EquatableArray<SvgNode>(
                [
                    new SvgRect
                    {
                        X = SvgLength.User(key.X),
                        Y = SvgLength.User(key.Y),
                        Width = SvgLength.User(key.Width),
                        Height = SvgLength.User(key.Height),
                    },
                ]),
            };
            _clips.Add(key, path);
            _definitions.Add(path);
        }

        return new SvgRef<SvgClipPath>(path.Id!);
    }

    /// <summary>
    ///     Adds the <c>rect</c> of a rectangle item, when the painter would draw anything of it.
    /// </summary>
    /// <param name="nodes">The nodes of the enclosing group.</param>
    /// <param name="item">The rectangle item.</param>
    private void AddRect(List<SvgNode> nodes, SceneRect item)
    {
        if (!IsFinite(item.X, item.Y, item.Width, item.Height) || item.Opacity <= 0)
        {
            return;
        }

        if (item.CornerRadii is { } radii)
        {
            // Corners with their own radii are an outline, not a rect
            AddGeometry(nodes, item, ScenePainter.RectanglePath(item.X, item.Y, item.Width, item.Height, radii));
            return;
        }

        AddBox(nodes, item, item.X, item.Y, item.Width, item.Height, item.CornerRadius, RoleClass(item.Role));
    }

    /// <summary>
    ///     Adds a <c>rect</c> that is filled and stroked as an item says.
    /// </summary>
    /// <param name="nodes">The nodes of the enclosing group.</param>
    /// <param name="item">The item whose paints apply.</param>
    /// <param name="x">The left edge.</param>
    /// <param name="y">The top edge.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="radius">The corner radius.</param>
    /// <param name="role">The class of the rectangle.</param>
    private void AddBox(List<SvgNode> nodes, SceneItem item, double x, double y, double width, double height, double radius, EquatableArray<string> role)
    {
        // A rectangle without area, as a single, draws nothing, and the corners are clamped to half the smaller side
        if (!Writable(x, y, width, height))
        {
            return;
        }

        var boxWidth = (float)width;
        var boxHeight = (float)height;
        if (!(boxWidth > 0f) || !(boxHeight > 0f))
        {
            return;
        }

        var corner = radius > 0 ? MathF.Min((float)radius, MathF.Min(boxWidth, boxHeight) / 2f) : 0f;
        var style = PaintOf(item, () => ScenePainter.RectanglePath(x, y, width, height, radius));
        if (style is null)
        {
            return;
        }

        nodes.Add(new SvgRect
        {
            X = SvgLength.User((float)x),
            Y = SvgLength.User((float)y),
            Width = SvgLength.User(boxWidth),
            Height = SvgLength.User(boxHeight),
            Rx = corner > 0 ? SvgLength.User(corner) : null,
            Ry = corner > 0 ? SvgLength.User(corner) : null,
            Style = style,
            Class = role,
        });
    }

    /// <summary>
    ///     Adds the <c>line</c> of a rule, when the painter would draw anything of it.
    /// </summary>
    /// <param name="nodes">The nodes of the enclosing group.</param>
    /// <param name="rule">The rule.</param>
    private void AddRule(List<SvgNode> nodes, SceneRule rule)
    {
        if (!IsFinite(rule.X, rule.Y, rule.X2, rule.Y2) || rule.Opacity <= 0 || (rule.X.CompareTo(rule.X2) == 0 && rule.Y.CompareTo(rule.Y2) == 0) || !Writable(rule.X, rule.Y, rule.X2, rule.Y2))
        {
            return;
        }

        var style = PaintOf(
            rule,
            () => new Geometry.PathBuilder().MoveTo(new Vector2((float)rule.X, (float)rule.Y)).LineTo(new Vector2((float)rule.X2, (float)rule.Y2)).Build(),
            fillable: false);
        if (style is null)
        {
            return;
        }

        nodes.Add(new SvgLine
        {
            X1 = SvgLength.User((float)rule.X),
            Y1 = SvgLength.User((float)rule.Y),
            X2 = SvgLength.User((float)rule.X2),
            Y2 = SvgLength.User((float)rule.Y2),
            Style = style,
            Class = RoleClass(rule.Role),
        });
    }

    /// <summary>
    ///     Adds the <c>polyline</c>, <c>polygon</c>, or <c>path</c> of a path item, when the painter would draw anything of it.
    /// </summary>
    /// <param name="nodes">The nodes of the enclosing group.</param>
    /// <param name="item">The path item.</param>
    private void AddPath(List<SvgNode> nodes, ScenePath item)
    {
        if (item.Segments.Count > 0)
        {
            if (item.Opacity > 0)
            {
                AddGeometry(nodes, item, ScenePainter.SegmentsPath(item, _scale));
            }

            return;
        }

        if (item.Points.Count < 2 || item.Opacity <= 0 || item.Points.Any(p => !IsFinite(p.X, p.Y) || !Writable(p.X, p.Y)))
        {
            return;
        }

        var style = PaintOf(item, () => PointsPath(item));
        if (style is null)
        {
            return;
        }

        var points = new EquatableArray<Vector2>([.. item.Points.Select(p => new Vector2((float)p.X, (float)p.Y))]);
        nodes.Add(item.Closed
            ? new SvgPolygon { Points = points, Style = style, Class = RoleClass(item.Role) }
            : new SvgPolyline { Points = points, Style = style, Class = RoleClass(item.Role) });
    }

    /// <summary>
    ///     Builds the outline of a path of straight legs, for what needs its geometry (the bounds of a gradient, the length of a dashed stroke).
    /// </summary>
    /// <param name="item">The path item.</param>
    /// <returns>The path.</returns>
    private static Path PointsPath(ScenePath item)
    {
        var builder = new Geometry.PathBuilder();
        for (var i = 0; i < item.Points.Count; i++)
        {
            var point = new Vector2((float)item.Points[i].X, (float)item.Points[i].Y);
            if (i == 0)
            {
                builder.MoveTo(point);
            }
            else
            {
                builder.LineTo(point);
            }
        }

        if (item.Closed)
        {
            builder.Close();
        }

        return builder.Build();
    }

    /// <summary>
    ///     Adds the <c>path</c> of a sector of an arc mark, translated to its center, when the painter would draw anything of it.
    /// </summary>
    /// <param name="nodes">The nodes of the enclosing group.</param>
    /// <param name="arc">The arc item.</param>
    private void AddArc(List<SvgNode> nodes, SceneArc arc)
    {
        // The center, the radii and the corner radius are lengths and must be drawable; the angles only have to be numbers
        if (!ScenePainter.IsBoundedAt(_scale, arc.X, arc.Y, arc.InnerRadius, arc.OuterRadius, arc.CornerRadius)
            || !IsFinite(arc.StartAngle, arc.EndAngle, arc.PadAngle)
            || arc.Opacity <= 0)
        {
            return;
        }

        AddGeometry(
            nodes,
            arc,
            ArcGeometry.Build(arc.InnerRadius, arc.OuterRadius, arc.StartAngle, arc.EndAngle, arc.PadAngle, arc.CornerRadius),
            Matrix3x2.CreateTranslation((float)arc.X, (float)arc.Y));
    }

    /// <summary>
    ///     Adds the <c>path</c> of a trail: the capsules of all its runs as one outline, filled and stroked once.
    /// </summary>
    /// <param name="nodes">The nodes of the enclosing group.</param>
    /// <param name="trail">The trail item.</param>
    private void AddTrail(List<SvgNode> nodes, SceneTrail trail)
    {
        if (trail.Opacity > 0)
        {
            AddGeometry(nodes, trail, ScenePainter.TrailPath(trail, _scale, _cancellationToken));
        }
    }

    /// <summary>
    ///     Adds the <c>circle</c> or <c>path</c> of a symbol, placed by its position and rotation, when the painter would draw anything of it.
    /// </summary>
    /// <param name="nodes">The nodes of the enclosing group.</param>
    /// <param name="symbol">The symbol item.</param>
    private void AddSymbol(List<SvgNode> nodes, SceneSymbol symbol)
    {
        if (!IsFinite(symbol.X, symbol.Y, symbol.Size, symbol.Angle) || symbol.Opacity <= 0 || !Writable(symbol.X, symbol.Y))
        {
            return;
        }

        // A circle is rotation invariant and needs no outline: it is the common mark of a scatter plot. A gradient needs the frame of the symbol, so it takes the general form
        var path = ScenePainter.SymbolPath(symbol.Shape, symbol.Size);
        if (symbol is { Shape: "circle", FillGradient: null } && path.Subpaths.Count > 0 && IsFinitePath(path))
        {
            var radius = (float)(Math.Sqrt(symbol.Size) / 2);
            var circleStyle = PaintOf(symbol, () => path);
            if (circleStyle is not null && radius > 0f)
            {
                nodes.Add(new SvgCircle
                {
                    Cx = SvgLength.User((float)symbol.X),
                    Cy = SvgLength.User((float)symbol.Y),
                    R = SvgLength.User(radius),
                    Style = circleStyle,
                    Class = RoleClass(symbol.Role),
                });
            }

            return;
        }

        // Rotate about the center first, then move the center to its position
        var placed = ScenePainter.Rotation(symbol.Angle) * Matrix3x2.CreateTranslation((float)symbol.X, (float)symbol.Y);
        AddGeometry(nodes, symbol, path, placed);
    }

    /// <summary>
    ///     Adds the <c>path</c> of a geometry that is filled and stroked as an item says.
    /// </summary>
    /// <param name="nodes">The nodes of the enclosing group.</param>
    /// <param name="item">The item whose paints apply.</param>
    /// <param name="path">The geometry in the units of the element.</param>
    /// <param name="transform">The placement of the geometry in the units of the group, or null for none.</param>
    private void AddGeometry(List<SvgNode> nodes, SceneItem item, Path path, Matrix3x2? transform = null)
    {
        if (path.Subpaths.Count == 0 || !IsFinitePath(path))
        {
            return;
        }

        var style = PaintOf(item, () => path);
        if (style is null)
        {
            return;
        }

        nodes.Add(new SvgPath
        {
            Style = style,
            D = new SvgPathData(path),
            Transform = transform,
            Class = RoleClass(item.Role),
        });
    }

    /// <summary>
    ///     Determines whether numbers are all finite.
    /// </summary>
    /// <param name="values">The numbers.</param>
    /// <returns><see langword="true"/> when none is NaN or infinite.</returns>
    private static bool IsFinite(params double[] values) => Array.TrueForAll(values, double.IsFinite);

    /// <summary>
    ///     Determines whether numbers can be written: each is finite as a single, because the writer cannot carry an infinity or a NaN.
    /// </summary>
    /// <param name="values">The numbers.</param>
    /// <returns><see langword="true"/> when every number fits a single.</returns>
    private static bool Writable(params double[] values) => Array.TrueForAll(values, v => float.IsFinite((float)v));

    /// <summary>
    ///     Determines whether every coordinate of a path is finite as a single.
    /// </summary>
    /// <param name="path">The path.</param>
    /// <returns><see langword="true"/> when the path can be written.</returns>
    private static bool IsFinitePath(Path path) =>
        path.Subpaths.All(subpath => IsFinitePoint(subpath.Start)
            && subpath.Commands.All(command => IsFinitePoint(command.EndPoint) && IsFinitePoint(command.Control1) && IsFinitePoint(command.Control2) && IsFinitePoint(command.Radius) && float.IsFinite(command.RotationDegrees)));

    /// <summary>
    ///     Determines whether a point has finite coordinates.
    /// </summary>
    /// <param name="point">The point.</param>
    /// <returns><see langword="true"/> when neither coordinate is NaN or infinite.</returns>
    private static bool IsFinitePoint(Vector2 point) => float.IsFinite(point.X) && float.IsFinite(point.Y);

    /// <summary>
    ///     Gets the class names of a role: <c>vl-{role}</c>, with white space replaced and the characters that XML cannot carry replaced.
    /// </summary>
    /// <param name="role">The role of the item.</param>
    /// <returns>One class name.</returns>
    private static EquatableArray<string> RoleClass(string role) =>
        new(["vl-" + XmlSafeText(string.Concat(role.Select(c => char.IsWhiteSpace(c) ? '-' : c))).Text]);

    /// <summary>
    ///     Replaces the characters that XML cannot carry.
    /// </summary>
    /// <param name="text">The text of a line.</param>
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

    /// <summary>
    ///     What makes two clip rectangles the same clip path.
    /// </summary>
    /// <param name="X">The left edge.</param>
    /// <param name="Y">The top edge.</param>
    /// <param name="Width">The width.</param>
    /// <param name="Height">The height.</param>
    private readonly record struct ClipKey(float X, float Y, float Width, float Height);
}
