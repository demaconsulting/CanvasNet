using System.Xml;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.MathMl.Layout;
using DemaConsulting.CanvasNet.Svg.Model;

namespace DemaConsulting.CanvasNet.MathMl;

/// <summary>
///     Builds the typed SVG document of a laid-out equation (a <see cref="MathBox"/> tree): the same items, in the same
///     order and at the same device positions as <see cref="MathMlPainter"/> paints them.
/// </summary>
/// <remarks>
///     <para>
///         <b>One layout, two outputs.</b> The raster painter and this builder read the same plan
///         (<see cref="MathMlPainter.Plan"/>) and the same placement, so an equation drawn onto a surface and the same
///         equation drawn from its SVG have the same shapes at the same pixels. The coordinates are device pixels of the
///         picture (the document is <c>width</c> by <c>height</c> user units with a matching <c>viewBox</c>), so scaling the
///         picture is a matter of the placement, as for the raster output.
///     </para>
///     <para>
///         <b>Text or path.</b> A glyph that is the glyph of a character (the characters of <c>mi</c>, <c>mn</c>,
///         <c>mo</c>, <c>mtext</c>, and the letters of the other tokens) becomes a <c>text</c> element holding that character
///         at the exact pen position of the glyph, with the font family, size, weight, style, and fill, so the SVG stays
///         searchable and accessible. A glyph no character stands for (a size variant, a piece of an assembled fence,
///         brace, or radical, or the missing-glyph box) is drawn as a <c>path</c> of its outline, transformed exactly as the
///         raster painter transforms it. Rules (the fraction bar, the overbar of a radical, table lines), backgrounds, and
///         the four sides of a border are <c>rect</c> elements.
///     </para>
///     <para>
///         <b>Fonts.</b> The text names the bundled math font first (<see cref="BundledFontFamily"/>, Noto Sans Math), then
///         the usual installed math fonts. The glyphs the bundled font lacks come from the bundled fallback chain (Noto Sans,
///         then Noto Sans Symbols 2), as in the raster output; a consumer that does not have these fonts substitutes its
///         own, and the positions of the glyphs stay as laid out. A consumer that resolves the family names to the bundled
///         fonts (CanvasNet does when the fonts are registered with its renderer) reproduces the raster output.
///     </para>
///     <para>The class is stateless and safe for concurrent use.</para>
/// </remarks>
internal static class MathMlSvgBuilder
{
    /// <summary>The family name of the bundled math font (Noto Sans Math), which the equation is laid out with.</summary>
    public const string BundledFontFamily = "Noto Sans Math";

    /// <summary>The font weight of the text: normal (400); the math font has one weight.</summary>
    private const float NormalWeight = 400;

    /// <summary>The first code point beyond the Basic Multilingual Plane, whose characters are surrogate pairs in XML text.</summary>
    private const int FirstSupplementaryCodePoint = 0x10000;

    /// <summary>
    ///     The font families written to every <c>text</c>, in order: the bundled math font the equation is laid out with,
    ///     then the math fonts that ship with the common systems (STIX Two Math, Cambria Math, Latin Modern Math), then
    ///     the CSS generic family <c>math</c> (which a browser maps to a math font), and last <c>serif</c>.
    /// </summary>
    internal static readonly EquatableArray<string> Families = new(
        [BundledFontFamily, "STIX Two Math", "Cambria Math", "Latin Modern Math", "math", "serif"]);

    /// <summary>
    ///     Builds the SVG document of an equation.
    /// </summary>
    /// <param name="root">The box of the <c>math</c> element.</param>
    /// <param name="placement">Where the equation is placed on the picture; the same one the raster painter would use.</param>
    /// <param name="width">The width of the picture in pixels.</param>
    /// <param name="height">The height of the picture in pixels.</param>
    /// <param name="background">The color of a rectangle that fills the picture first, or null for a transparent picture.</param>
    /// <param name="maxPaintedGlyphs">The largest number of glyphs that may be drawn.</param>
    /// <param name="title">The text alternative of the equation (the <c>title</c> of the document), or null for none.</param>
    /// <param name="cancellationToken">The cancellation token of the call.</param>
    /// <returns>The document.</returns>
    /// <exception cref="OperationCanceledException">Thrown when the token is canceled.</exception>
    /// <exception cref="MathMlRenderException">Thrown, before anything is built, when there are more glyphs than allowed.</exception>
    public static SvgDocument Build(
        MathBox root,
        MathPlacement placement,
        int width,
        int height,
        Rgba32? background,
        int maxPaintedGlyphs,
        string? title,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(root);
        cancellationToken.ThrowIfCancellationRequested();

        var plan = MathMlPainter.Plan(root, maxPaintedGlyphs);
        var pool = new SvgStylePool();
        var nodes = new List<SvgNode>(plan.Count + 1);
        if (background is { } fill)
        {
            nodes.Add(Rect(0, 0, width, height, fill, pool));
        }

        var visited = 0;
        foreach (var (item, x, y, _) in plan)
        {
            if (++visited % MathMlPainter.CancellationInterval == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            switch (item)
            {
                case GlyphItem glyph:
                    if (Glyph(glyph, x, y, placement, pool) is { } node)
                    {
                        nodes.Add(node);
                    }

                    break;
                case BackgroundItem backgroundItem:
                    AddRect(nodes, backgroundItem.Rect.Offset(x, y), backgroundItem.Color, placement, pool);
                    break;
                case RuleItem rule:
                    AddRect(nodes, rule.Rect.Offset(x, y), rule.Color, placement, pool);
                    break;
                case BorderItem border:
                    foreach (var side in MathMlPainter.BorderSides(border, x, y))
                    {
                        AddRect(nodes, side, border.Color, placement, pool);
                    }

                    break;
            }
        }

        var svg = new SvgRoot
        {
            Width = SvgLength.User(width),
            Height = SvgLength.User(height),
            ViewBox = new SvgViewBox(0, 0, width, height),
            Children = new EquatableArray<SvgNode>([.. nodes]),
            Extras = string.IsNullOrWhiteSpace(title) ? null : new SvgExtras(Title: title),
        };
        return new SvgDocument(svg);
    }

    /// <summary>
    ///     Builds the node of a glyph: a <c>text</c> for the glyph of a character, else a <c>path</c> of its outline.
    /// </summary>
    /// <param name="glyph">The glyph item.</param>
    /// <param name="x">The x of the origin of its box.</param>
    /// <param name="y">The y of the origin of its box.</param>
    /// <param name="placement">The placement.</param>
    /// <param name="pool">The style pool of the document.</param>
    /// <returns>The node, or null for a glyph without contours.</returns>
    private static SvgNode? Glyph(GlyphItem glyph, double x, double y, MathPlacement placement, SvgStylePool pool)
    {
        var transform = MathMlPainter.GlyphTransform(glyph, x, y, placement);
        if (IsTextGlyph(glyph))
        {
            // The pen position of the glyph on its baseline is where its character starts
            var style = new SvgStyle
            {
                Fill = SvgValue<SvgPaint>.Of(new SvgPaintColor(glyph.Color)),
                FontFamily = SvgValue<EquatableArray<string>>.Of(Families),
                FontSize = SvgValue<SvgLength>.Of(SvgLength.User((float)(glyph.Size * placement.Scale))),
                FontWeight = SvgValue<SvgFontWeight>.Of(new SvgFontWeight(SvgFontWeightKind.Number, NormalWeight)),
                FontStyle = SvgValue<SvgFontSlant>.Of(SvgFontSlant.Normal),
            };
            return new SvgText
            {
                Style = pool.Intern(style),
                Position = new SvgTextPosition(
                    new EquatableArray<SvgLength>([SvgLength.User(transform.M31)]),
                    new EquatableArray<SvgLength>([SvgLength.User(transform.M32)]),
                    default,
                    default,
                    default,
                    null),
                Content = new EquatableArray<SvgNode>([new SvgTextRun(char.ConvertFromUtf32(glyph.CodePoint!.Value))]),
            };
        }

        var outline = glyph.Font.GetGlyphOutline(glyph.Glyph);
        if (outline.Subpaths.Count == 0)
        {
            return null;
        }

        return new SvgPath
        {
            Style = pool.Intern(FillStyle(glyph.Color)),
            D = new SvgPathData(outline.Transform(transform)),
        };
    }

    /// <summary>
    ///     Decides whether a glyph can be written as the text of its character: the character is known, XML can carry it,
    ///     and the bundled math font with its fallback chain resolves the character to this very glyph, so any renderer
    ///     that has these fonts draws the glyph that was laid out.
    /// </summary>
    /// <param name="glyph">The glyph item.</param>
    /// <returns>True when the glyph is written as text.</returns>
    private static bool IsTextGlyph(GlyphItem glyph)
    {
        if (glyph.CodePoint is not { } codePoint || glyph.Glyph == 0 || !IsXmlCharacter(codePoint))
        {
            return false;
        }

        var (font, index) = MathFont.Default.Resolve(codePoint);
        return ReferenceEquals(font, glyph.Font) && index == glyph.Glyph;
    }

    /// <summary>
    ///     Determines whether XML text can carry a character.
    /// </summary>
    /// <param name="codePoint">The code point.</param>
    /// <returns>True when it is a legal XML character.</returns>
    private static bool IsXmlCharacter(int codePoint) =>
        codePoint >= FirstSupplementaryCodePoint ? codePoint <= 0x10FFFF : XmlConvert.IsXmlChar((char)codePoint);

    /// <summary>
    ///     Adds the <c>rect</c> of a rectangle of the layout, when it has an area.
    /// </summary>
    /// <param name="nodes">The nodes of the document.</param>
    /// <param name="rect">The rectangle in CSS pixels relative to the math origin.</param>
    /// <param name="color">The fill color.</param>
    /// <param name="placement">The placement.</param>
    /// <param name="pool">The style pool of the document.</param>
    private static void AddRect(List<SvgNode> nodes, MathRect rect, Rgba32 color, MathPlacement placement, SvgStylePool pool)
    {
        if (MathMlPainter.DeviceRect(rect, placement) is { } device)
        {
            nodes.Add(Rect(device.X, device.Y, device.Width, device.Height, color, pool));
        }
    }

    /// <summary>
    ///     Builds a filled rectangle.
    /// </summary>
    /// <param name="x">The left edge.</param>
    /// <param name="y">The top edge.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="color">The fill color.</param>
    /// <param name="pool">The style pool of the document.</param>
    /// <returns>The rectangle.</returns>
    private static SvgRect Rect(float x, float y, float width, float height, Rgba32 color, SvgStylePool pool) =>
        new()
        {
            X = SvgLength.User(x),
            Y = SvgLength.User(y),
            Width = SvgLength.User(width),
            Height = SvgLength.User(height),
            Style = pool.Intern(FillStyle(color)),
        };

    /// <summary>
    ///     Creates the style of a shape that is filled with a color and not stroked.
    /// </summary>
    /// <param name="color">The fill color.</param>
    /// <returns>The style, not yet interned.</returns>
    private static SvgStyle FillStyle(Rgba32 color) => new() { Fill = SvgValue<SvgPaint>.Of(new SvgPaintColor(color)) };
}
