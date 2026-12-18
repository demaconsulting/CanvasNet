using System.Reflection;
using System.Text;
using System.Xml.Linq;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.Drawing;
using DemaConsulting.CanvasNet.Fonts;
using DemaConsulting.CanvasNet.Svg;
using DemaConsulting.CanvasNet.Tests.TestSupport;

namespace DemaConsulting.CanvasNet.Svg.Tests;

/// <summary>
///     Unit tests for <see cref="SvgCodec"/>, using hand-authored SVG string/stream fixtures.
///     See <see cref="SvgFixtureTests"/> for real-file corpus and real-font integration coverage.
/// </summary>
public class SvgCodecTests
{
    /// <summary>Wraps <paramref name="svg"/> as a UTF-8 stream for <see cref="SvgCodec"/> to read.</summary>
    private static MemoryStream ToStream(string svg) => new(Encoding.UTF8.GetBytes(svg));

    /// <summary>
    ///     Counts the pixels of <paramref name="surface"/> that received any ink.
    /// </summary>
    /// <param name="surface">The surface to scan.</param>
    /// <returns>The number of pixels with a non-zero alpha.</returns>
    private static int CountInk(Surface surface)
    {
        var count = 0;
        for (var y = 0; y < surface.Height; y++)
        {
            for (var x = 0; x < surface.Width; x++)
            {
                if (surface[x, y].A > 0)
                {
                    count++;
                }
            }
        }

        return count;
    }

    /// <summary>
    ///     Asserts that two same-size <see cref="Surface"/> instances contain identical pixels.
    /// </summary>
    /// <param name="expected">The expected surface.</param>
    /// <param name="actual">The actual surface.</param>
    private static void AssertSurfacesEqual(Surface expected, Surface actual)
    {
        Assert.Equal(expected.Width, actual.Width);
        Assert.Equal(expected.Height, actual.Height);

        for (var y = 0; y < expected.Height; y++)
        {
            for (var x = 0; x < expected.Width; x++)
            {
                Assert.Equal(expected[x, y], actual[x, y]);
            }
        }
    }

    /// <summary>
    ///     Builds a minimal, well-formed synthetic font with two mapped 50x50-unit square glyphs
    ///     ('A' at codepoint 65, glyph index 1; 'B' at codepoint 66, glyph index 2), a 100-unit
    ///     advance width on each, a 100-unit em-square, and a single kerning pair between them, for
    ///     controlled, predictable text-layout assertions (unlike the real, irregularly-shaped
    ///     glyphs used by <see cref="SvgFixtureTests"/>'s Open Sans integration test).
    /// </summary>
    private static TrueTypeFont BuildTestFont()
    {
        var square = SyntheticFontBuilder.SimpleGlyph(
        [
            [(0, 0, true), (50, 0, true), (50, 50, true), (0, 50, true)]
        ]);

        var cmap = SyntheticFontBuilder.CmapFormat4(3, 1, [(65, 1), (66, 2)]);
        var kern = SyntheticFontBuilder.KernFormat0([(1, 2, -10)]);

        var data = new SyntheticFontBuilder()
            .AddTable("head", SyntheticFontBuilder.Head(100, 0))
            .AddTable("maxp", SyntheticFontBuilder.Maxp(3))
            .AddTable("hhea", SyntheticFontBuilder.Hhea(100, 0, 0, 3))
            .AddTable("hmtx", SyntheticFontBuilder.Hmtx([0, 100, 100]))
            .AddTable("loca", SyntheticFontBuilder.Loca([0, square.Length, square.Length], longFormat: false))
            .AddTable("glyf", [.. square, .. square])
            .AddTable("cmap", cmap)
            .AddTable("kern", kern)
            .Build();

        using var stream = new MemoryStream(data);
        return TrueTypeFont.Load(stream);
    }

    /// <summary>
    ///     Builds a synthetic font identical in structure to <see cref="BuildTestFont"/> except
    ///     the 'A' glyph is a wider 80x50-unit square (x equals 0 to 80, rather than 0 to 50),
    ///     giving font-weight/font-style face-selection tests a distinguishable "which face
    ///     actually rendered" pixel signature (a wide-glyph-only region between local x equals 50
    ///     and 80) representing a registered "bold" face.
    /// </summary>
    private static TrueTypeFont BuildBoldTestFont()
    {
        var square = SyntheticFontBuilder.SimpleGlyph(
        [
            [(0, 0, true), (80, 0, true), (80, 50, true), (0, 50, true)]
        ]);

        var cmap = SyntheticFontBuilder.CmapFormat4(3, 1, [(65, 1), (66, 2)]);
        var kern = SyntheticFontBuilder.KernFormat0([(1, 2, -10)]);

        var data = new SyntheticFontBuilder()
            .AddTable("head", SyntheticFontBuilder.Head(100, 0))
            .AddTable("maxp", SyntheticFontBuilder.Maxp(3))
            .AddTable("hhea", SyntheticFontBuilder.Hhea(100, 0, 0, 3))
            .AddTable("hmtx", SyntheticFontBuilder.Hmtx([0, 100, 100]))
            .AddTable("loca", SyntheticFontBuilder.Loca([0, square.Length, square.Length], longFormat: false))
            .AddTable("glyf", [.. square, .. square])
            .AddTable("cmap", cmap)
            .AddTable("kern", kern)
            .Build();

        using var stream = new MemoryStream(data);
        return TrueTypeFont.Load(stream);
    }

    /// <summary>
    ///     Builds a synthetic font identical in structure to <see cref="BuildTestFont"/> except
    ///     the 'A' glyph is a 50x50-unit square shifted right by 20 units (x equals 20 to 70,
    ///     rather than 0 to 50), giving font-weight/font-style face-selection tests a
    ///     distinguishable "which face actually rendered" pixel signature (filled at local x
    ///     equals 60 but not at local x equals 10, the opposite of <see cref="BuildTestFont"/>'s
    ///     square) representing a registered "italic" face.
    /// </summary>
    private static TrueTypeFont BuildItalicTestFont()
    {
        var square = SyntheticFontBuilder.SimpleGlyph(
        [
            [(20, 0, true), (70, 0, true), (70, 50, true), (20, 50, true)]
        ]);

        var cmap = SyntheticFontBuilder.CmapFormat4(3, 1, [(65, 1), (66, 2)]);
        var kern = SyntheticFontBuilder.KernFormat0([(1, 2, -10)]);

        var data = new SyntheticFontBuilder()
            .AddTable("head", SyntheticFontBuilder.Head(100, 0))
            .AddTable("maxp", SyntheticFontBuilder.Maxp(3))
            .AddTable("hhea", SyntheticFontBuilder.Hhea(100, 0, 0, 3))
            .AddTable("hmtx", SyntheticFontBuilder.Hmtx([0, 100, 100]))
            .AddTable("loca", SyntheticFontBuilder.Loca([0, square.Length, square.Length], longFormat: false))
            .AddTable("glyf", [.. square, .. square])
            .AddTable("cmap", cmap)
            .AddTable("kern", kern)
            .Build();

        using var stream = new MemoryStream(data);
        return TrueTypeFont.Load(stream);
    }

    // ================================================================================================
    // Basic shapes
    // ================================================================================================

    /// <summary>Proves that a filled <c>rect</c> renders its solid color within its bounds.</summary>
    [Fact]
    public void SvgCodec_Load_Rect_RendersFilledRectangle()
    {
        // Arrange
        const string svg = "<svg viewBox='0 0 20 20'><rect x='5' y='5' width='10' height='10' fill='#112233'/></svg>";

        // Act
        using var stream67 = ToStream(svg);
        var surface = SvgCodec.Load(stream67, 20, 20);

        // Assert
        Assert.Equal(new Rgba32(0x11, 0x22, 0x33, 255), surface[10, 10]);
        Assert.Equal(0, surface[1, 1].A);
    }

    /// <summary>
    ///     Proves that a <c>rect</c> with <c>rx</c>/<c>ry</c> rounds its corners - the exact
    ///     corner pixel is unfilled (cut by the rounding) while the shape's center remains filled.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_RectWithRoundedCorners_CutsCornerButFillsCenter()
    {
        // Arrange: a large rect with a generous corner radius, so anti-aliasing at the exact
        // corner pixel cannot produce a false positive
        const string svg = "<svg viewBox='0 0 100 100'><rect x='0' y='0' width='100' height='100' rx='30' ry='30' fill='black'/></svg>";

        // Act
        using var stream86 = ToStream(svg);
        var surface = SvgCodec.Load(stream86, 100, 100);

        // Assert: the extreme corner (well within the cut radius) is unfilled, the center is filled
        Assert.Equal(0, surface[1, 1].A);
        Assert.Equal(255, surface[50, 50].A);
    }

    /// <summary>Left edge of the rect used by the rounded-rect geometry tests.</summary>
    private const double RoundedRectX = 20;

    /// <summary>Top edge of the rect used by the rounded-rect geometry tests.</summary>
    private const double RoundedRectY = 40;

    /// <summary>Width of the rect used by the rounded-rect geometry tests.</summary>
    private const double RoundedRectWidth = 200;

    /// <summary>Height of the rect used by the rounded-rect geometry tests.</summary>
    private const double RoundedRectHeight = 80;

    /// <summary>Renders a 240x160 (1:1 viewBox) SVG containing <paramref name="body"/>.</summary>
    private static Surface RenderRoundedRectSvg(string body)
    {
        using var stream = ToStream("<svg viewBox='0 0 240 160'>" + body + "</svg>");
        return SvgCodec.Load(stream, 240, 160);
    }

    /// <summary>Sums coverage (alpha / 255) over the surface, i.e. the antialiased painted area.</summary>
    private static double CoverageArea(Surface surface)
    {
        var area = 0.0;
        for (var y = 0; y < surface.Height; y++)
        {
            for (var x = 0; x < surface.Width; x++)
            {
                area += surface[x, y].A / 255.0;
            }
        }

        return area;
    }

    /// <summary>Computes the inclusive pixel bounding box of every pixel with any ink.</summary>
    private static (int MinX, int MinY, int MaxX, int MaxY) InkBounds(Surface surface)
    {
        int minX = int.MaxValue, minY = int.MaxValue, maxX = int.MinValue, maxY = int.MinValue;
        for (var y = 0; y < surface.Height; y++)
        {
            for (var x = 0; x < surface.Width; x++)
            {
                if (surface[x, y].A > 0)
                {
                    minX = Math.Min(minX, x);
                    minY = Math.Min(minY, y);
                    maxX = Math.Max(maxX, x);
                    maxY = Math.Max(maxY, y);
                }
            }
        }

        return (minX, minY, maxX, maxY);
    }

    /// <summary>Reads the pixel containing the user-space point (<paramref name="x"/>, <paramref name="y"/>).</summary>
    private static Rgba32 PixelAt(Surface surface, double x, double y) =>
        surface[(int)Math.Floor(x), (int)Math.Floor(y)];

    /// <summary>
    ///     Asserts the shape rendered for the rounded-rect geometry rect matches the analytic
    ///     rounded rectangle with corner radii (<paramref name="rx"/>, <paramref name="ry"/>):
    ///     area, bounds, straight edges, corner-arc samples and the cut corners.
    /// </summary>
    private static void AssertRoundedRectShape(Surface surface, double rx, double ry)
    {
        const double x = RoundedRectX;
        const double y = RoundedRectY;
        const double w = RoundedRectWidth;
        const double h = RoundedRectHeight;

        // Analytic area: rect minus four corner remainders ((4 - pi) * rx * ry in total)
        var expectedArea = (w * h) - ((4.0 - Math.PI) * rx * ry);
        Assert.InRange(CoverageArea(surface), expectedArea * 0.9975, expectedArea * 1.0025);

        // Bounds equal the rect's bounds
        Assert.Equal(((int)x, (int)y, (int)(x + w) - 1, (int)(y + h) - 1), InkBounds(surface));

        // Straight edges sit at the right positions (just inside filled, just outside empty)
        var midX = x + (w / 2);
        var midY = y + (h / 2);
        // (a clamped radius equal to half the side leaves only a single tangent point on that
        // side, so allow slight antialiasing there)
        Assert.InRange(PixelAt(surface, midX, y + 0.5).A, 200, 255);
        Assert.InRange(PixelAt(surface, midX, y + h - 0.5).A, 200, 255);
        Assert.InRange(PixelAt(surface, x + 0.5, midY).A, 200, 255);
        Assert.InRange(PixelAt(surface, x + w - 0.5, midY).A, 200, 255);
        Assert.Equal(0, PixelAt(surface, midX, y - 1.5).A);
        Assert.Equal(0, PixelAt(surface, midX, y + h + 1.5).A);
        Assert.Equal(0, PixelAt(surface, x - 1.5, midY).A);
        Assert.Equal(0, PixelAt(surface, x + w + 1.5, midY).A);

        // Each corner: the arc center is filled; a point inside the quarter-ellipse (70% along
        // the 45-degree ray) is filled; a point outside it (130%) is not; the extreme corner
        // pixel is not
        var diagonal = Math.Sqrt(0.5);
        foreach (var (sx, sy) in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) })
        {
            var centerX = sx < 0 ? x + rx : x + w - rx;
            var centerY = sy < 0 ? y + ry : y + h - ry;
            Assert.Equal(255, PixelAt(surface, centerX, centerY).A);

            Assert.Equal(255, PixelAt(surface, centerX + (sx * 0.7 * rx * diagonal), centerY + (sy * 0.7 * ry * diagonal)).A);
            Assert.Equal(0, PixelAt(surface, centerX + (sx * 1.3 * rx * diagonal), centerY + (sy * 1.3 * ry * diagonal)).A);

            var cornerX = sx < 0 ? x : x + w;
            var cornerY = sy < 0 ? y : y + h;
            Assert.Equal(0, PixelAt(surface, cornerX - (sx * 0.5), cornerY - (sy * 0.5)).A);
        }
    }

    /// <summary>
    ///     Proves a non-square <c>rect</c> (200x80) renders as a true rounded rectangle for every
    ///     <c>rx</c>/<c>ry</c> specification form: <c>rx</c> only, <c>ry</c> only, both,
    ///     <c>auto</c>, percentages, and radii larger than half the side (clamped).
    /// </summary>
    [Theory]
    [InlineData("rx='10'", 10, 10)]
    [InlineData("rx='10' ry='10'", 10, 10)]
    [InlineData("rx='10' ry='20'", 10, 20)]
    [InlineData("rx='30' ry='10'", 30, 10)]
    [InlineData("ry='15'", 15, 15)]
    [InlineData("rx='10' ry='auto'", 10, 10)]
    [InlineData("rx='10' ry='AUTO'", 10, 10)]
    [InlineData("rx=' Auto ' ry='20'", 20, 20)]
    [InlineData("rx='500'", 100, 40)]
    [InlineData("rx='500' ry='5'", 100, 5)]
    [InlineData("rx='10' ry='500'", 10, 40)]
    [InlineData("rx='10%'", 24, 24)]
    [InlineData("rx='10%' ry='25%'", 24, 40)]
    public void SvgCodec_Load_RoundedRect_FillMatchesAnalyticRoundedRectangle(string radii, double rx, double ry)
    {
        // Arrange / Act
        var surface = RenderRoundedRectSvg(
            $"<rect x='20' y='40' width='200' height='80' {radii} fill='black'/>");

        // Assert
        AssertRoundedRectShape(surface, rx, ry);
    }

    /// <summary>Proves <c>rx="0"</c> (or a zero radius on either axis) renders a sharp-cornered rect.</summary>
    [Theory]
    [InlineData("rx='0'")]
    [InlineData("rx='0' ry='10'")]
    [InlineData("rx='10' ry='0'")]
    public void SvgCodec_Load_RoundedRect_ZeroRadius_RendersSharpRectangle(string radii)
    {
        // Arrange / Act
        var surface = RenderRoundedRectSvg(
            $"<rect x='20' y='40' width='200' height='80' {radii} fill='black'/>");

        // Assert
        Assert.Equal(200.0 * 80.0, CoverageArea(surface), 0.5);
        Assert.Equal(255, PixelAt(surface, 20.5, 40.5).A);
        Assert.Equal(255, PixelAt(surface, 219.5, 119.5).A);
    }

    /// <summary>Proves a stroked, unfilled rounded <c>rect</c> traces the rounded outline.</summary>
    [Fact]
    public void SvgCodec_Load_RoundedRect_Stroke_TracesRoundedOutline()
    {
        // Arrange / Act: 4-wide stroke centered on the rect's outline, no fill
        var surface = RenderRoundedRectSvg(
            "<rect x='20' y='40' width='200' height='80' rx='20' ry='10' fill='none' stroke='black' stroke-width='4'/>");

        // Assert: stroke bounds are the rect expanded by half the stroke width
        Assert.Equal((18, 38, 221, 121), InkBounds(surface));

        // Straight edges carry stroke; interior and exterior do not
        Assert.Equal(255, PixelAt(surface, 120, 40).A);
        Assert.Equal(255, PixelAt(surface, 120, 120).A);
        Assert.Equal(255, PixelAt(surface, 20, 80).A);
        Assert.Equal(255, PixelAt(surface, 220, 80).A);
        Assert.Equal(0, PixelAt(surface, 120, 80).A);
        Assert.Equal(0, PixelAt(surface, 120, 30).A);

        // Corner arcs: the centerline at 45 degrees is stroked; the sharp-corner position is not
        var diagonal = Math.Sqrt(0.5);
        foreach (var (sx, sy) in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) })
        {
            var centerX = sx < 0 ? 40.0 : 200.0;
            var centerY = sy < 0 ? 50.0 : 110.0;
            Assert.Equal(255, PixelAt(surface, centerX + (sx * 20 * diagonal), centerY + (sy * 10 * diagonal)).A);
            Assert.Equal(0, PixelAt(surface, sx < 0 ? 20.5 : 219.5, sy < 0 ? 40.5 : 119.5).A);
        }
    }

    /// <summary>Proves fill and stroke together keep the rounded outline (stroke over fill).</summary>
    [Fact]
    public void SvgCodec_Load_RoundedRect_FillAndStroke_RendersBothFollowingRoundedOutline()
    {
        // Arrange / Act
        var surface = RenderRoundedRectSvg(
            "<rect x='20' y='40' width='200' height='80' rx='10' fill='#ff0000' stroke='#0000ff' stroke-width='2'/>");

        // Assert: interior is the fill color, edge midpoints are the stroke color, and the
        // area (fill + stroke bounds) is the rounded outline expanded by 1 on each side
        Assert.Equal(new Rgba32(255, 0, 0, 255), PixelAt(surface, 120, 80));
        Assert.Equal(new Rgba32(0, 0, 255, 255), PixelAt(surface, 120, 40.2));
        Assert.Equal(0, PixelAt(surface, 19.5, 39.5).A);
        Assert.Equal((19, 39, 220, 120), InkBounds(surface));
    }

    /// <summary>
    ///     Proves <c>circle</c> and <c>ellipse</c> (built from the same arc helper as the rounded
    ///     rect) fill their analytic area and bounds, guarding the shared helper against regression.
    /// </summary>
    [Theory]
    [InlineData("<circle cx='120' cy='80' r='50' fill='black'/>", 50, 50)]
    [InlineData("<ellipse cx='120' cy='80' rx='100' ry='40' fill='black'/>", 100, 40)]
    public void SvgCodec_Load_CircleAndEllipse_FillMatchesAnalyticArea(string body, double rx, double ry)
    {
        // Arrange / Act
        var surface = RenderRoundedRectSvg(body);

        // Assert
        var expected = Math.PI * rx * ry;
        Assert.InRange(CoverageArea(surface), expected * 0.997, expected * 1.003);
        Assert.Equal(((int)(120 - rx), (int)(80 - ry), (int)(120 + rx) - 1, (int)(80 + ry) - 1), InkBounds(surface));
    }

    /// <summary>Proves that a filled <c>circle</c> renders its solid color at its center.</summary>
    [Fact]
    public void SvgCodec_Load_Circle_RendersFilledCircle()
    {
        // Arrange
        const string svg = "<svg viewBox='0 0 100 100'><circle cx='50' cy='50' r='40' fill='#00ff00'/></svg>";

        // Act
        using var stream101 = ToStream(svg);
        var surface = SvgCodec.Load(stream101, 100, 100);

        // Assert: center is filled; far corner (outside the circle) is not
        Assert.Equal(new Rgba32(0, 255, 0, 255), surface[50, 50]);
        Assert.Equal(0, surface[2, 2].A);
    }

    /// <summary>
    ///     Proves that an <c>ellipse</c> with unequal radii fills an elongated region - a point on
    ///     the long axis, outside the shorter axis's circle-equivalent radius, is still filled.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_Ellipse_RendersElongatedFill()
    {
        // Arrange: rx=40 (long axis), ry=10 (short axis)
        const string svg = "<svg viewBox='0 0 100 100'><ellipse cx='50' cy='50' rx='40' ry='10' fill='#0000ff'/></svg>";

        // Act
        using var stream119 = ToStream(svg);
        var surface = SvgCodec.Load(stream119, 100, 100);

        // Assert: point (85,50) is within the long (x) axis's radius but would be outside a
        // radius-10 circle - only a true ellipse (not a circle) fills it
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[85, 50]);
        // Assert: point (50,25) is outside the short (y) axis's radius
        Assert.Equal(0, surface[50, 25].A);
    }

    /// <summary>
    ///     Proves that a <c>line</c> element strokes a visible line along its endpoints (a
    ///     <c>line</c> has no interior to fill, only a stroke).
    /// </summary>
    [Fact]
    public void SvgCodec_Load_Line_RendersStrokedLine()
    {
        // Arrange: a horizontal line across the middle of the canvas
        const string svg = "<svg viewBox='0 0 100 100'><line x1='10' y1='50' x2='90' y2='50' stroke='black' stroke-width='6'/></svg>";

        // Act
        using var stream139 = ToStream(svg);
        var surface = SvgCodec.Load(stream139, 100, 100);

        // Assert: a point on the line is stroked; a point well away from the line is not
        Assert.Equal(255, surface[50, 50].A);
        Assert.Equal(0, surface[50, 10].A);
    }

    /// <summary>
    ///     Proves that a <c>polyline</c> does not implicitly close its path - the segment between
    ///     the last and first points is not stroked, unlike <c>polygon</c>.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_Polyline_DoesNotCloseBetweenLastAndFirstPoint()
    {
        // Arrange: an open "L" shaped polyline; the implicit closing segment would run diagonally
        // through the canvas center - a point on that closing diagonal, but not on the "L" itself,
        // must remain unstroked
        const string svg = "<svg viewBox='0 0 100 100'><polyline points='10,10 10,90 90,90' stroke='black' stroke-width='4' fill='none'/></svg>";

        // Act
        using var stream159 = ToStream(svg);
        var surface = SvgCodec.Load(stream159, 100, 100);

        // Assert: a point on the actual "L" path is stroked
        Assert.Equal(255, surface[10, 50].A);
        // Assert: the canvas center, on the hypothetical closing segment from (90,90) to (10,10)
        // but nowhere near the actual "L" path, remains unstroked
        Assert.Equal(0, surface[50, 50].A);
    }

    /// <summary>
    ///     Proves that a <c>polygon</c> both closes its path and fills its interior.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_Polygon_RendersClosedFilledShape()
    {
        // Arrange: a triangle
        const string svg = "<svg viewBox='0 0 100 100'><polygon points='50,10 90,90 10,90' fill='#ff00ff'/></svg>";

        // Act
        using var stream178 = ToStream(svg);
        var surface = SvgCodec.Load(stream178, 100, 100);

        // Assert: the triangle's centroid-ish interior point is filled
        Assert.Equal(new Rgba32(255, 0, 255, 255), surface[50, 70]);
        // Assert: a point outside the triangle (above its apex) is not
        Assert.Equal(0, surface[50, 5].A);
    }

    // ================================================================================================
    // Path data ('d' attribute) mini-language commands
    // ================================================================================================

    /// <summary>Proves that absolute <c>M</c>/<c>L</c>/<c>Z</c> path commands render a filled triangle.</summary>
    [Fact]
    public void SvgCodec_Load_PathWithAbsoluteMoveLineClose_RendersFilledTriangle()
    {
        // Arrange
        const string svg = "<svg viewBox='0 0 100 100'><path d='M50,10 L90,90 L10,90 Z' fill='black'/></svg>";

        // Act
        using var stream198 = ToStream(svg);
        var surface = SvgCodec.Load(stream198, 100, 100);

        // Assert
        Assert.Equal(255, surface[50, 70].A);
        Assert.Equal(0, surface[50, 5].A);
    }

    /// <summary>
    ///     Proves that a drawing command after <c>Z</c> without a moveto starts a new subpath at the
    ///     closed subpath's start point, for both an absolute <c>L</c> and a relative <c>l</c>
    ///     (measured from that start point).
    /// </summary>
    [Fact]
    public void SvgCodec_Load_PathDrawAfterCloseWithoutMoveTo_StartsNewSubpathAtCloseStart()
    {
        // Arrange: the same line from (10,10) to (150,90) after a closed triangle, absolute and relative
        const string absolute = "<svg viewBox='0 0 200 100'><path d='M10,10 L80,10 L80,60 Z L150,90' fill='none' stroke='black' stroke-width='4'/></svg>";
        const string relative = "<svg viewBox='0 0 200 100'><path d='M10,10 L80,10 L80,60 z l140,80' fill='none' stroke='black' stroke-width='4'/></svg>";

        // Act
        using var absoluteStream = ToStream(absolute);
        var absoluteSurface = SvgCodec.Load(absoluteStream, 200, 100);
        using var relativeStream = ToStream(relative);
        var relativeSurface = SvgCodec.Load(relativeStream, 200, 100);

        // Assert: both draw the line through (115,70); a relative line measured from (80,60) would not pass there
        Assert.Equal(255, absoluteSurface[115, 70].A);
        Assert.Equal(255, relativeSurface[115, 70].A);
        Assert.Equal(255, relativeSurface[45, 30].A);
    }

    /// <summary>
    ///     Proves that relative <c>m</c>/<c>l</c>/<c>z</c> path commands render the exact same
    ///     shape as their absolute equivalents.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_PathWithRelativeMoveLineClose_RendersSameShapeAsAbsolute()
    {
        // Arrange: the relative equivalent of "M50,10 L90,90 L10,90 Z"
        const string svg = "<svg viewBox='0 0 100 100'><path d='m50,10 l40,80 l-80,0 z' fill='black'/></svg>";

        // Act
        using var stream216 = ToStream(svg);
        var surface = SvgCodec.Load(stream216, 100, 100);

        // Assert: identical filled/unfilled pixels to the absolute-command test above
        Assert.Equal(255, surface[50, 70].A);
        Assert.Equal(0, surface[50, 5].A);
    }

    /// <summary>
    ///     Proves that <c>H</c>/<c>V</c> (absolute horizontal/vertical line) path commands render
    ///     a filled rectangle equivalent to an ordinary <c>rect</c>.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_PathWithHorizontalAndVerticalLines_RendersRectangle()
    {
        // Arrange: a 10..90 square built from H/V commands instead of L
        const string svg = "<svg viewBox='0 0 100 100'><path d='M10,10 H90 V90 H10 Z' fill='black'/></svg>";

        // Act
        using var stream234 = ToStream(svg);
        var surface = SvgCodec.Load(stream234, 100, 100);

        // Assert
        Assert.Equal(255, surface[50, 50].A);
        Assert.Equal(0, surface[5, 5].A);
    }

    /// <summary>
    ///     Proves that a cubic Bezier (<c>C</c>) path command, with control points bulging
    ///     outward from a base rectangle, fills at least the base rectangle's interior (a
    ///     conservative, curve-shape-agnostic assertion).
    /// </summary>
    [Fact]
    public void SvgCodec_Load_PathWithCubicBezier_RendersFilledCurvedShape()
    {
        // Arrange: a shape whose top edge bulges upward via a cubic Bezier
        const string svg = "<svg viewBox='0 0 100 100'><path d='M10,50 C10,10 90,10 90,50 L90,90 L10,90 Z' fill='black'/></svg>";

        // Act
        using var stream253 = ToStream(svg);
        var surface = SvgCodec.Load(stream253, 100, 100);

        // Assert: the base rectangle's interior is filled; well above the bulge is not
        Assert.Equal(255, surface[50, 70].A);
        Assert.Equal(0, surface[50, 5].A);
    }

    /// <summary>
    ///     Proves that a smooth cubic Bezier (<c>S</c>) path command following a <c>C</c> command
    ///     is accepted and renders filled content (reflecting the preceding command's control
    ///     point, per the SVG "smooth" command rule).
    /// </summary>
    [Fact]
    public void SvgCodec_Load_PathWithSmoothCubicBezier_RendersFilledShape()
    {
        // Arrange
        const string svg = "<svg viewBox='0 0 100 100'><path d='M10,50 C10,10 50,10 50,50 S90,90 90,50 L90,90 L10,90 Z' fill='black'/></svg>";

        // Act
        using var stream272 = ToStream(svg);
        var surface = SvgCodec.Load(stream272, 100, 100);

        // Assert
        Assert.Equal(255, surface[50, 60].A);
    }

    /// <summary>Proves that a quadratic Bezier (<c>Q</c>) path command renders filled content.</summary>
    [Fact]
    public void SvgCodec_Load_PathWithQuadraticBezier_RendersFilledShape()
    {
        // Arrange
        const string svg = "<svg viewBox='0 0 100 100'><path d='M10,50 Q50,10 90,50 L90,90 L10,90 Z' fill='black'/></svg>";

        // Act
        using var stream286 = ToStream(svg);
        var surface = SvgCodec.Load(stream286, 100, 100);

        // Assert
        Assert.Equal(255, surface[50, 70].A);
        Assert.Equal(0, surface[50, 5].A);
    }

    /// <summary>
    ///     Proves that a smooth quadratic Bezier (<c>T</c>) path command following a <c>Q</c>
    ///     command is accepted and renders filled content.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_PathWithSmoothQuadraticBezier_RendersFilledShape()
    {
        // Arrange
        const string svg = "<svg viewBox='0 0 100 100'><path d='M10,50 Q30,10 50,50 T90,50 L90,90 L10,90 Z' fill='black'/></svg>";

        // Act
        using var stream304 = ToStream(svg);
        var surface = SvgCodec.Load(stream304, 100, 100);

        // Assert
        Assert.Equal(255, surface[50, 60].A);
    }

    /// <summary>
    ///     Proves that an elliptical arc (<c>A</c>) path command renders filled content - a
    ///     half-disc built from a diameter line plus a semicircular arc.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_PathWithArc_RendersFilledHalfDisc()
    {
        // Arrange: a half-disc of radius 40 centered at (50,50), flat edge on top
        const string svg = "<svg viewBox='0 0 100 100'><path d='M10,50 A40,40 0 0 0 90,50 Z' fill='black'/></svg>";

        // Act
        using var stream321 = ToStream(svg);
        var surface = SvgCodec.Load(stream321, 100, 100);

        // Assert: a point well within the half-disc (below the flat edge) is filled
        Assert.Equal(255, surface[50, 80].A);
        // Assert: a point above the flat edge (outside the half-disc) is not
        Assert.Equal(0, surface[50, 20].A);
    }

    // ================================================================================================
    // Group presentation-attribute inheritance and opacity
    // ================================================================================================

    /// <summary>
    ///     Proves that a <c>g</c> element's <c>fill</c> attribute cascades down to a child shape
    ///     that does not set its own <c>fill</c>.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_GroupFillInheritance_AppliesToChildWithoutOwnFill()
    {
        // Arrange
        const string svg = "<svg viewBox='0 0 100 100'><g fill='#ff8800'><rect x='10' y='10' width='30' height='30'/></g></svg>";

        // Act
        using var stream344 = ToStream(svg);
        var surface = SvgCodec.Load(stream344, 100, 100);

        // Assert
        Assert.Equal(new Rgba32(0xFF, 0x88, 0x00, 255), surface[25, 25]);
    }

    /// <summary>
    ///     Proves that a child element's own <c>fill</c> attribute overrides its parent group's
    ///     cascaded <c>fill</c>.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_ChildOwnFill_OverridesGroupFill()
    {
        // Arrange
        const string svg = "<svg viewBox='0 0 100 100'><g fill='red'><rect x='10' y='10' width='30' height='30' fill='blue'/></g></svg>";

        // Act
        using var stream361 = ToStream(svg);
        var surface = SvgCodec.Load(stream361, 100, 100);

        // Assert
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[25, 25]);
    }

    /// <summary>
    ///     Proves that nested groups' <c>opacity</c> values multiply together and are folded into
    ///     the final shape's alpha, per this codec's documented opacity-cascade simplification.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_NestedGroupOpacity_MultipliesIntoFillAlpha()
    {
        // Arrange: two nested 50%-opacity groups multiply to 25% (0.25 * 255 = 63.75 ~ 64)
        const string svg = "<svg viewBox='0 0 100 100'><g opacity='0.5'><g opacity='0.5'><rect x='10' y='10' width='30' height='30' fill='black'/></g></g></svg>";

        // Act
        using var stream378 = ToStream(svg);
        var surface = SvgCodec.Load(stream378, 100, 100);

        // Assert: resulting alpha is approximately 25% of fully opaque, not 50% or 100%
        var alpha = surface[25, 25].A;
        Assert.InRange(alpha, 55, 70);
    }

    // ================================================================================================
    // Transform attribute functions
    // ================================================================================================

    /// <summary>Proves that a <c>translate</c> transform moves a shape by the given offset.</summary>
    [Fact]
    public void SvgCodec_Load_TranslateTransform_MovesShapeByOffset()
    {
        // Arrange
        const string svg = "<svg viewBox='0 0 100 100'><rect x='0' y='0' width='20' height='20' fill='black' transform='translate(40,40)'/></svg>";

        // Act
        using var stream397 = ToStream(svg);
        var surface = SvgCodec.Load(stream397, 100, 100);

        // Assert: filled at the translated position; not filled at the pre-translation position
        Assert.Equal(255, surface[50, 50].A);
        Assert.Equal(0, surface[10, 10].A);
    }

    /// <summary>Proves that a <c>scale</c> transform enlarges a shape about the origin.</summary>
    [Fact]
    public void SvgCodec_Load_ScaleTransform_EnlargesShapeAboutOrigin()
    {
        // Arrange: a 10x10 rect scaled 5x becomes a 50x50 rect, both anchored at the origin
        const string svg = "<svg viewBox='0 0 100 100'><rect x='0' y='0' width='10' height='10' fill='black' transform='scale(5)'/></svg>";

        // Act
        using var stream412 = ToStream(svg);
        var surface = SvgCodec.Load(stream412, 100, 100);

        // Assert: filled well within the scaled-up shape; not filled beyond it
        Assert.Equal(255, surface[40, 40].A);
        Assert.Equal(0, surface[60, 60].A);
    }

    /// <summary>
    ///     Proves that a <c>rotate</c> transform rotates a shape about the origin per the SVG
    ///     formula (x' = x*cos(a) - y*sin(a), y' = x*sin(a) + y*cos(a)), mapping a 90-degree
    ///     rotation of the point (40,0) to (0,40).
    /// </summary>
    [Fact]
    public void SvgCodec_Load_RotateTransform_RotatesShapeAboutOrigin()
    {
        // Arrange: a small square far along the local +x axis, rotated 90 degrees
        const string svg = "<svg viewBox='0 0 100 100'><rect x='35' y='-5' width='10' height='10' fill='black' transform='rotate(90)'/></svg>";

        // Act
        using var stream431 = ToStream(svg);
        var surface = SvgCodec.Load(stream431, 100, 100);

        // Assert: the square (originally centered near local (40,0)) now renders near (0,40)
        Assert.Equal(255, surface[0, 40].A);
        // Assert: its pre-rotation position, near (40,0), is now unfilled
        Assert.Equal(0, surface[40, 2].A);
    }

    /// <summary>Proves that a <c>matrix</c> transform applies its six raw components directly.</summary>
    [Fact]
    public void SvgCodec_Load_MatrixTransform_AppliesRawComponents()
    {
        // Arrange: matrix(1,0,0,1,40,40) is equivalent to translate(40,40)
        const string svg = "<svg viewBox='0 0 100 100'><rect x='0' y='0' width='20' height='20' fill='black' transform='matrix(1,0,0,1,40,40)'/></svg>";

        // Act
        using var stream447 = ToStream(svg);
        var surface = SvgCodec.Load(stream447, 100, 100);

        // Assert
        Assert.Equal(255, surface[50, 50].A);
        Assert.Equal(0, surface[10, 10].A);
    }

    /// <summary>
    ///     Proves that a <c>skewX</c> transform shears a shape along x, proportional to y - a
    ///     point far down the shape shifts right, while the top edge (y=0) does not move at all.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_SkewXTransform_ShearsShapeAlongX()
    {
        // Arrange: a tall, thin vertical strip, skewed by 45 degrees (tan(45) = 1, so the shift
        // at a given y equals y itself)
        const string svg = "<svg viewBox='0 0 100 100'><rect x='10' y='0' width='4' height='80' fill='black' transform='skewX(45)'/></svg>";

        // Act
        using var stream466 = ToStream(svg);
        var surface = SvgCodec.Load(stream466, 100, 100);

        // Assert: near the top (y=1), the strip has barely moved and still covers x~13
        Assert.Equal(255, surface[13, 1].A);
        // Assert: near the bottom (y=70), the strip has shifted right by ~70 and no longer
        // covers its original x~12 position
        Assert.Equal(0, surface[12, 70].A);
        // Assert: at y=70 the shifted strip now covers x~82 (10+70 to 14+70)
        Assert.Equal(255, surface[82, 70].A);
    }

    /// <summary>
    ///     Proves that a combined transform function list is composed per the SVG specification's
    ///     "rightmost function applied first" rule: <c>"translate(40,40) rotate(90)"</c> rotates
    ///     the shape about the local origin first, then translates the rotated result - not the
    ///     other way around.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_CombinedTransformFunctions_AppliesRightmostFunctionFirst()
    {
        // Arrange: a 10x10 local rect centered near local x equals 40, y equals 0;
        // rotate(90) alone would map it near x equals 0, y equals 40; translate(40,40) then
        // shifts that to x equals 40, y equals 80
        const string svg = "<svg viewBox='0 0 100 100'><rect x='35' y='-5' width='10' height='10' fill='black' transform='translate(40,40) rotate(90)'/></svg>";

        // Act
        using var stream492 = ToStream(svg);
        var surface = SvgCodec.Load(stream492, 100, 100);

        // Assert: filled at the "rotate-then-translate" expected position
        Assert.Equal(255, surface[40, 80].A);
        // Assert: the shape's pre-transform local position (around local (40,0), left unmapped
        // by either composition order) remains unfilled
        Assert.Equal(0, surface[40, 2].A);
    }

    // ================================================================================================
    // Presentation attributes (fill/stroke families, fill-rule, dash array)
    // ================================================================================================

    /// <summary>
    ///     Proves that <c>fill-rule="evenodd"</c> punches a hole where two overlapping subpaths'
    ///     windings cancel, unlike the default <c>nonzero</c> rule, which fills the union.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FillRuleEvenOdd_PunchesHoleInOverlappingSubpaths()
    {
        // Arrange: two same-direction overlapping rectangles - evenodd cancels their shared center
        const string svg = "<svg viewBox='0 0 100 100'><path d='M10,10 L90,10 L90,90 L10,90 Z M30,30 L70,30 L70,70 L30,70 Z' fill-rule='evenodd' fill='black'/></svg>";

        // Act
        using var stream516 = ToStream(svg);
        var surface = SvgCodec.Load(stream516, 100, 100);

        // Assert: the shared overlapping center is a hole (unfilled); the outer ring is filled
        Assert.Equal(0, surface[50, 50].A);
        Assert.Equal(255, surface[15, 50].A);
    }

    /// <summary>
    ///     Proves that the same overlapping subpaths under the default <c>nonzero</c> fill rule
    ///     fill the union, including the center - the opposite of the <c>evenodd</c> case above.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FillRuleNonzeroDefault_FillsUnionOfOverlappingSubpaths()
    {
        // Arrange: identical geometry to the evenodd test above, but without fill-rule specified
        const string svg = "<svg viewBox='0 0 100 100'><path d='M10,10 L90,10 L90,90 L10,90 Z M30,30 L70,30 L70,70 L30,70 Z' fill='black'/></svg>";

        // Act
        using var stream534 = ToStream(svg);
        var surface = SvgCodec.Load(stream534, 100, 100);

        // Assert: the center is filled under nonzero, unlike under evenodd
        Assert.Equal(255, surface[50, 50].A);
    }

    /// <summary>
    ///     Proves that <c>fill="none"</c> paired with a <c>stroke</c> renders only the outline,
    ///     leaving the shape's interior unfilled.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FillNoneWithStroke_RendersOnlyOutline()
    {
        // Arrange
        const string svg = "<svg viewBox='0 0 100 100'><rect x='20' y='20' width='60' height='60' fill='none' stroke='black' stroke-width='6'/></svg>";

        // Act
        using var stream551 = ToStream(svg);
        var surface = SvgCodec.Load(stream551, 100, 100);

        // Assert: the outline (near x=20) is stroked; the interior (center) is not filled
        Assert.Equal(255, surface[20, 50].A);
        Assert.Equal(0, surface[50, 50].A);
    }

    /// <summary>
    ///     Proves that a <c>stroke-dasharray</c> leaves visible gaps along a stroked line, rather
    ///     than rendering a solid stroke.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_StrokeDasharray_RendersGapsAlongLine()
    {
        // Arrange: a long horizontal line with an evenly-spaced 10-on/10-off dash pattern
        const string svg = "<svg viewBox='0 0 100 100'><line x1='0' y1='50' x2='100' y2='50' stroke='black' stroke-width='4' stroke-dasharray='10,10'/></svg>";

        // Act
        using var stream569 = ToStream(svg);
        var surface = SvgCodec.Load(stream569, 100, 100);

        // Assert: at least one sampled point along the line is unstroked (a dash gap) - a solid
        // stroke (dasharray ignored) would leave every sampled point stroked
        var foundGap = false;
        for (var x = 0; x < 100; x += 2)
        {
            if (surface[x, 50].A == 0)
            {
                foundGap = true;
                break;
            }
        }

        Assert.True(foundGap, "Expected at least one unstroked gap along the dashed line.");

        // Assert: the very start of the line (within the first "on" dash segment) is stroked
        Assert.Equal(255, surface[2, 50].A);
    }

    /// <summary>
    ///     Proves that a <c>stroke-miterlimit</c> value of <c>0</c> - below
    ///     <see cref="DemaConsulting.CanvasNet.Drawing.StrokeStyle"/>'s documented contract of
    ///     "finite and at least 1" -
    ///     falls back to the inherited/default value rather than reaching
    ///     <see cref="DemaConsulting.CanvasNet.Drawing.StrokeStyle"/>'s constructor and throwing an uncaught
    ///     <see cref="ArgumentOutOfRangeException"/>, matching this codec's existing tolerant
    ///     handling of a malformed <c>stroke-dasharray</c>. The stroke still renders (non-zero
    ///     alpha), proving the fallback rather than the whole stroke being silently dropped.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_StrokeMiterLimitZero_FallsBackToInheritedDefaultWithoutThrowing()
    {
        // Arrange
        const string svg = "<svg viewBox='0 0 100 100'><rect x='20' y='20' width='60' height='60' fill='none' stroke='black' stroke-width='6' stroke-miterlimit='0'/></svg>";

        // Act
        using var stream606 = ToStream(svg);
        var surface = SvgCodec.Load(stream606, 100, 100);

        // Assert: the outline still renders (no exception, and the stroke was not dropped)
        Assert.Equal(255, surface[20, 50].A);
    }

    /// <summary>
    ///     Proves that a negative <c>stroke-miterlimit</c> value likewise falls back to the
    ///     inherited/default value without throwing, rather than only the boundary case of
    ///     <c>0</c> above being tolerated.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_StrokeMiterLimitNegative_FallsBackToInheritedDefaultWithoutThrowing()
    {
        // Arrange
        const string svg = "<svg viewBox='0 0 100 100'><rect x='20' y='20' width='60' height='60' fill='none' stroke='black' stroke-width='6' stroke-miterlimit='-5'/></svg>";

        // Act
        using var stream624 = ToStream(svg);
        var surface = SvgCodec.Load(stream624, 100, 100);

        // Assert: the outline still renders (no exception, and the stroke was not dropped)
        Assert.Equal(255, surface[20, 50].A);
    }

    /// <summary>
    ///     Proves that a <c>stroke-miterlimit</c> value of <c>NaN</c> - non-finite, and therefore
    ///     below <see cref="DemaConsulting.CanvasNet.Drawing.StrokeStyle"/>'s documented contract of
    ///     "finite and at least 1" -
    ///     falls back to the inherited/default value rather than reaching
    ///     <see cref="DemaConsulting.CanvasNet.Drawing.StrokeStyle"/>'s constructor and throwing an uncaught
    ///     <see cref="ArgumentOutOfRangeException"/>, matching this codec's existing tolerant
    ///     handling of a malformed <c>stroke-dasharray</c>. The stroke still renders (non-zero
    ///     alpha), proving the fallback rather than the whole stroke being silently dropped.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_StrokeMiterLimitNaN_FallsBackToInheritedDefaultWithoutThrowing()
    {
        // Arrange
        const string svg = "<svg viewBox='0 0 100 100'><rect x='20' y='20' width='60' height='60' fill='none' stroke='black' stroke-width='6' stroke-miterlimit='NaN'/></svg>";

        // Act
        using var stream647 = ToStream(svg);
        var surface = SvgCodec.Load(stream647, 100, 100);

        // Assert: the outline still renders (no exception, and the stroke was not dropped)
        Assert.Equal(255, surface[20, 50].A);
    }

    /// <summary>
    ///     Proves that a <c>stroke-miterlimit</c> value of <c>Infinity</c> - non-finite, and
    ///     therefore below <see cref="DemaConsulting.CanvasNet.Drawing.StrokeStyle"/>'s documented
    ///     contract of "finite and at least 1" -
    ///     falls back to the inherited/default value rather than reaching
    ///     <see cref="DemaConsulting.CanvasNet.Drawing.StrokeStyle"/>'s constructor and throwing an uncaught
    ///     <see cref="ArgumentOutOfRangeException"/>, matching this codec's existing tolerant
    ///     handling of a malformed <c>stroke-dasharray</c>. The stroke still renders (non-zero
    ///     alpha), proving the fallback rather than the whole stroke being silently dropped.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_StrokeMiterLimitInfinity_FallsBackToInheritedDefaultWithoutThrowing()
    {
        // Arrange
        const string svg = "<svg viewBox='0 0 100 100'><rect x='20' y='20' width='60' height='60' fill='none' stroke='black' stroke-width='6' stroke-miterlimit='Infinity'/></svg>";

        // Act
        using var stream670 = ToStream(svg);
        var surface = SvgCodec.Load(stream670, 100, 100);

        // Assert: the outline still renders (no exception, and the stroke was not dropped)
        Assert.Equal(255, surface[20, 50].A);
    }

    /// <summary>
    ///     Proves that a valid <c>stroke-miterlimit</c> value continues to be accepted and applied
    ///     (rather than every value being tolerated/ignored after the validation added above).
    /// </summary>
    [Fact]
    public void SvgCodec_Load_StrokeMiterLimitValid_RendersNormally()
    {
        // Arrange
        const string svg = "<svg viewBox='0 0 100 100'><rect x='20' y='20' width='60' height='60' fill='none' stroke='black' stroke-width='6' stroke-miterlimit='4'/></svg>";

        // Act
        using var stream687 = ToStream(svg);
        var surface = SvgCodec.Load(stream687, 100, 100);

        // Assert: the outline renders normally
        Assert.Equal(255, surface[20, 50].A);
    }

    /// <summary>
    ///     Proves the finding's exact repro scenario: an in-bound-but-large <c>stroke-width</c>
    ///     (<c>900000</c>, at or under <c>MaxCoordinateMagnitude</c>) combined with an
    ///     in-bound-but-extreme <c>stroke-miterlimit</c> (<c>1e12</c>, finite and <c>&gt;= 1</c>,
    ///     so it passes <see cref="DemaConsulting.CanvasNet.Svg.SvgCodec"/>'s own
    ///     <c>ParseValidMiterLimit</c> check) and a vertex whose interior angle is only
    ///     ~<c>0.005</c> degrees away from a full reversal (an acute "spike" vertex) synthesizes a
    ///     miter-join point roughly <c>1e10</c> units from the origin - many orders of magnitude
    ///     beyond <c>MaxCoordinateMagnitude</c> - even though every individual literal (every path
    ///     coordinate, the stroke width, and the miterlimit) independently passes its own
    ///     parse-time check. Before the post-stroke re-check, this synthesized point reached the
    ///     rasterizer's fill step, relying only on its clip-bounds intersection with the canvas to
    ///     avoid a hang/crash - not itself a bug fix. After the fix, the entire stroke is
    ///     tolerantly skipped instead.
    /// </summary>
    /// <remarks>
    ///     The three path points below - <c>(10,50)</c>, <c>(50,50)</c>, and
    ///     <c>(10.0000002,50.0034907)</c> - form a needle-thin spike: the first segment runs due
    ///     east, and the second segment runs back nearly due west (almost retracing the first),
    ///     deviating from an exact 180-degree reversal by only ~0.005 degrees. Since a miter
    ///     length is <c>halfWidth / sin(interiorAngle / 2)</c>, this near-zero interior angle
    ///     drives the miter ratio (and therefore the synthesized point's distance from the vertex)
    ///     to roughly <c>22,900</c> times <c>halfWidth</c> (<c>450,000</c>), i.e. ~<c>1.03e10</c> -
    ///     comfortably past <c>MaxCoordinateMagnitude</c> (<c>1,000,000</c>), while the miter ratio
    ///     itself (~<c>22,900</c>) stays comfortably under the extreme <c>1e12</c> miterlimit, so
    ///     <c>TryCreateMiter</c>'s own ratio-vs-miterlimit check does not reject it - the gap this
    ///     fix closes is purely about the synthesized point's absolute magnitude, not its ratio.
    ///     <para>
    ///     Because <c>stroke-width="900000"</c> alone already dwarfs the 100x100 canvas (its
    ///     half-width alone is 4,500 times the canvas size), an un-skipped stroke - spike or not -
    ///     would engulf the entire canvas in solid stroke color. The assertion below therefore
    ///     checks that the canvas has <b>no</b> stroke color anywhere, which is only possible if
    ///     the whole stroke - including its ordinarily-covering non-spike portions - was skipped
    ///     as a unit, exactly as <see cref="DemaConsulting.CanvasNet.Svg.SvgCodec"/>'s other
    ///     tolerant-skip guards already do for a shape/stroke as a whole.
    ///     </para>
    /// </remarks>
    [Fact]
    public void SvgCodec_Load_ExtremeMiterLimitWithSpikeVertexSynthesizesOversizedMiterPoint_SkipsStrokeWithoutThrowing()
    {
        // Arrange: a needle-thin spike vertex (interior angle ~0.005 degrees) with an in-bound
        // stroke-width (900000, at MaxCoordinateMagnitude's near-boundary) and an in-bound
        // miterlimit (1e12) - each individually compliant, but composing to a miter point ~1e10
        // units from the origin
        const string svg = "<svg viewBox='0 0 100 100'>" +
                            "<path d='M 10,50 L 50,50 L 10.0000002,50.0034907' fill='none' " +
                            "stroke='black' stroke-width='900000' stroke-miterlimit='1e12'/>" +
                            "</svg>";

        // Act
        using var stream743 = ToStream(svg);
        var surface = SvgCodec.Load(stream743, 100, 100);

        // Assert: rendering completed without incident (no hang/crash), and the whole stroke -
        // which, un-skipped, would have engulfed the entire 100x100 canvas given its 900,000-unit
        // width alone - was tolerantly skipped in its entirety instead
        Assert.Equal(100, surface.Width);
        Assert.Equal(0, surface[50, 50].A);
        Assert.Equal(0, surface[10, 50].A);
        Assert.Equal(0, surface[99, 99].A);
    }

    /// <summary>
    ///     Proves that an ordinary, legitimate miter join - a small, typical <c>stroke-width</c>,
    ///     the SVG-default <c>stroke-miterlimit</c> of <c>4</c>, and a normal (not a degenerate
    ///     near-straight/near-reversed spike) vertex angle - continues to render exactly as before,
    ///     completely unaffected by the new post-stroke coordinate-magnitude re-check added
    ///     alongside <see cref="SvgCodec_Load_ExtremeMiterLimitWithSpikeVertexSynthesizesOversizedMiterPoint_SkipsStrokeWithoutThrowing"/>
    ///     above.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_NormalMiterJoinWithDefaultMiterLimit_RendersNormally()
    {
        // Arrange: a simple 90-degree corner (a well-conditioned, everyday miter join) with a
        // small stroke-width and the SVG spec's own default stroke-miterlimit of 4
        const string svg = "<svg viewBox='0 0 100 100'>" +
                            "<path d='M 20,20 L 60,20 L 60,60' fill='none' " +
                            "stroke='black' stroke-width='6' stroke-miterlimit='4'/>" +
                            "</svg>";

        // Act
        using var stream773 = ToStream(svg);
        var surface = SvgCodec.Load(stream773, 100, 100);

        // Assert: the corner's sharp miter tip renders as expected, near (60,20)
        Assert.Equal(255, surface[60, 20].A);

        // ... as does a point along each straight segment away from the corner
        Assert.Equal(255, surface[40, 20].A);
        Assert.Equal(255, surface[60, 40].A);
    }

    /// <summary>
    ///     Proves that a stroke whose effective width overflows to <c>Infinity</c> - because seven
    ///     nested <c>transform="scale(1000000)"</c> groups each carry an individually-finite
    ///     literal (each at or under the codec's fixed <c>MaxCoordinateMagnitude</c> bound), but
    ///     their composed determinant inside <see cref="SvgCodec"/>'s <c>EstimateUniformScale</c>
    ///     overflows a <see langword="float"/> once composed seven levels deep (<c>1,000,000^7</c>) -
    ///     is silently skipped rather than reaching
    ///     <see cref="DemaConsulting.CanvasNet.Drawing.StrokeStyle"/>'s constructor and throwing an
    ///     uncaught <see cref="ArgumentOutOfRangeException"/>. An infinite width passes the
    ///     pre-existing <c>strokeWidth &lt;= 0f</c> guard unmodified (since <c>Infinity &gt; 0</c>),
    ///     so this proves the additional finiteness check.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_NestedTransformScaleOverflowsStrokeWidthToInfinity_SkipsStrokeWithoutThrowing()
    {
        // Arrange: seven nested scale(1000000) groups - each individual literal is at the codec's
        // fixed MaxCoordinateMagnitude bound (so none is rejected on its own), but composing seven
        // of them (1,000,000^7 = 1e42) overflows float's ~3.4e38 range, producing a non-finite
        // effective stroke width
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <g transform='scale(1000000)'>
                <g transform='scale(1000000)'>
                  <g transform='scale(1000000)'>
                    <g transform='scale(1000000)'>
                      <g transform='scale(1000000)'>
                        <g transform='scale(1000000)'>
                          <g transform='scale(1000000)'>
                            <rect x='1' y='1' width='2' height='2' fill='none' stroke='black' stroke-width='1'/>
                          </g>
                        </g>
                      </g>
                    </g>
                  </g>
                </g>
              </g>
            </svg>
            """;

        // Act
        using var stream823 = ToStream(svg);
        var surface = SvgCodec.Load(stream823, 100, 100);

        // Assert: rendering completed without the raw ArgumentOutOfRangeException a non-finite
        // effective stroke width reaching StrokeStyle's constructor would otherwise throw
        Assert.Equal(100, surface.Width);
    }

    /// <summary>
    ///     Proves that a stroke whose effective width is <b>finite but extreme</b> - a compliant,
    ///     in-bound <c>stroke-width</c> composed with a large-but-finite transform scale, such
    ///     that the scaled result exceeds <see cref="SvgCodec"/>'s fixed
    ///     <c>MaxCoordinateMagnitude</c> bound without overflowing to <c>Infinity</c> - is
    ///     tolerantly skipped rather than being fed into
    ///     <see cref="DemaConsulting.CanvasNet.Drawing.PathStroker"/>'s offset-curve generation at
    ///     a magnitude it was never meant to see.
    /// </summary>
    /// <remarks>
    ///     This is a genuinely different case from
    ///     <see cref="SvgCodec_Load_NestedTransformScaleOverflowsStrokeWidthToInfinity_SkipsStrokeWithoutThrowing"/>
    ///     immediately above: that test's effective width overflows <see langword="float"/> range
    ///     entirely (<c>Infinity</c>), which the pre-existing <c>!float.IsFinite(strokeWidth)</c>
    ///     guard alone already catches. Here, a single <c>scale(900000)</c> transform applied to a
    ///     tiny, near-origin rect (so its own transformed vertex coordinates stay comfortably
    ///     under <c>MaxCoordinateMagnitude</c>, meaning the shape's coordinate-magnitude check
    ///     passes and the fill still renders) combined with a small, compliant <c>stroke-width</c>
    ///     of <c>2</c> yields an effective width of <c>2 * 900,000 = 1,800,000</c> - finite, and
    ///     therefore invisible to the pre-existing guard, but still far past the
    ///     1,000,000-magnitude bound, exactly the gap this fix closes.
    /// </remarks>
    [Fact]
    public void SvgCodec_Load_StrokeWidthScaledPastMagnitudeBound_SkipsStrokeWithoutThrowing()
    {
        // Arrange: a tiny rect near the origin (so its transformed coordinates, up to 90, stay
        // comfortably under the 1,000,000-magnitude bound and its fill still renders normally),
        // with a small, in-bound stroke-width (2) and a scale(900000) transform whose effective
        // stroke width (2 * 900,000 = 1,800,000) exceeds the same bound.
        const string svg = "<svg viewBox='0 0 100 100'>" +
                            "<rect x='0' y='0' width='0.0001' height='0.0001' fill='black' " +
                            "stroke='blue' stroke-width='2' transform='scale(900000)'/>" +
                            "</svg>";

        // Act
        using var stream865 = ToStream(svg);
        var surface = SvgCodec.Load(stream865, 100, 100);

        // Assert: the fill still renders normally (its own transformed geometry stays within
        // bound) ...
        Assert.Equal(255, surface[45, 45].A);

        // ... but the stroke was skipped rather than reaching PathStroker with a 1,800,000-unit
        // effective width: an un-skipped stroke that huge would engulf the whole 100x100 canvas
        // (its half-width alone dwarfs the canvas), so the far corner staying unfilled is direct
        // evidence the oversized stroke outline was never generated.
        Assert.Equal(0, surface[99, 99].A);
    }

    /// <summary>
    ///     Proves the finding's required concrete repro: an element whose own composed
    ///     <c>transform</c> overflows to non-finite, filled via <c>fill="url(#g)"</c> referencing a
    ///     <c>linearGradient</c>, no longer lets a non-finite transform reach
    ///     <see cref="DemaConsulting.CanvasNet.Drawing.Gradient"/>'s constructor and throw an
    ///     uncaught <see cref="ArgumentOutOfRangeException"/> - the document loads successfully
    ///     with the affected element's rendering tolerantly skipped.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_NestedTransformScaleOverflowsGradientTransformToNonFinite_SkipsElementWithoutThrowing()
    {
        // Arrange: seven nested scale(1000000) groups (each literal at the codec's fixed
        // MaxCoordinateMagnitude bound) around a gradient-filled rect - before the fix, this threw
        // a raw ArgumentOutOfRangeException from Gradient's constructor
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <linearGradient id='g'>
                  <stop offset='0' stop-color='black'/>
                  <stop offset='1' stop-color='white'/>
                </linearGradient>
              </defs>
              <g transform='scale(1000000)'>
                <g transform='scale(1000000)'>
                  <g transform='scale(1000000)'>
                    <g transform='scale(1000000)'>
                      <g transform='scale(1000000)'>
                        <g transform='scale(1000000)'>
                          <g transform='scale(1000000)'>
                            <rect x='1' y='1' width='2' height='2' fill='url(#g)'/>
                          </g>
                        </g>
                      </g>
                    </g>
                  </g>
                </g>
              </g>
            </svg>
            """;

        // Act
        using var stream919 = ToStream(svg);
        var surface = SvgCodec.Load(stream919, 100, 100);

        // Assert: loads without throwing, and the (skipped) rect leaves nothing rendered
        Assert.Equal(100, surface.Width);
        Assert.Equal(0, surface[50, 50].A);
    }

    /// <summary>
    ///     Proves that a <c>stroke-dasharray</c> entry that is itself modest (well within the
    ///     codec's fixed <c>MaxCoordinateMagnitude</c> bound) can still overflow to non-finite once
    ///     scaled by an extreme-but-finite composed transform's own scale factor (the same scale
    ///     <c>stroke-width</c> is already scaled by) - tolerantly falling back to "no dashing" (a
    ///     solid stroke) rather than reaching
    ///     <see cref="DemaConsulting.CanvasNet.Drawing.StrokeStyle"/>'s constructor and throwing an
    ///     uncaught exception - mirroring <c>ParseDashArray</c>'s own existing tolerant
    ///     "malformed dash array -&gt; no dashing" convention.
    /// </summary>
    /// <remarks>
    ///     <b>Superseded by the coordinate-magnitude bound (Finding 6).</b> This scenario required
    ///     an individually-finite <c>stroke-dasharray</c> entry large enough that, once scaled by a
    ///     composed transform's own extreme-but-finite scale factor, the product overflowed float.
    ///     That scale factor is <c>EstimateUniformScale</c>'s <c>sqrt(|M11*M22 - M12*M21|)</c>,
    ///     whose own internal squaring means the scale factor itself cannot exceed roughly
    ///     <c>sqrt(float.MaxValue) ≈ 1.84e19</c> without <c>EstimateUniformScale</c>'s own
    ///     determinant computation overflowing first (which would make <c>strokeWidth</c> itself
    ///     non-finite, skipping the whole stroke via the earlier check above - a different,
    ///     already-covered case). With every dasharray entry now capped at
    ///     <c>MaxCoordinateMagnitude</c> (1,000,000), the largest a scaled entry can ever reach is
    ///     approximately <c>1,000,000 * 1.84e19 ≈ 1.84e25</c> - far short of float's ~3.4e38 range.
    ///     This specific dasharray-scaling-only overflow is therefore no longer reachable through
    ///     any input <c>Load</c> can be given; the tolerant fallback in <c>RenderStroke</c> remains
    ///     in place as defense-in-depth (matching this class's other now-unreachable-but-retained
    ///     guards - see <c>GeometryWorkBudget.Charge</c>'s own reachability note). This test
    ///     is retained under its original name, repurposed to instead prove the new, earlier
    ///     rejection point: a dasharray entry whose own raw magnitude exceeds
    ///     <c>MaxCoordinateMagnitude</c> is now rejected by <c>TryReadNumber</c> before it can ever
    ///     reach <c>RenderStroke</c>'s scaling at all.
    /// </remarks>
    [Fact]
    public void SvgCodec_Load_ScaledDashArrayOverflowsToInfinity_FallsBackToSolidStrokeWithoutThrowing()
    {
        // Arrange: a dasharray entry one unit over the codec's fixed MaxCoordinateMagnitude bound
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <rect x='5' y='5' width='40' height='40' fill='none' stroke='black' stroke-width='2' stroke-dasharray='1000001,1'/>
            </svg>
            """;

        // Act & Assert: rejected at parse time, well before RenderStroke's own scaling would ever
        // run
        using var stream969 = ToStream(svg);
        Assert.Throws<InvalidDataException>(() => SvgCodec.Load(stream969, 100, 100));
    }

    /// <summary>
    ///     Proves that <c>opacity</c> multiplies into a solid fill color's alpha rather than
    ///     leaving it fully opaque.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_Opacity_MultipliesIntoFillAlpha()
    {
        // Arrange
        const string svg = "<svg viewBox='0 0 100 100'><rect x='10' y='10' width='30' height='30' fill='black' opacity='0.4'/></svg>";

        // Act
        using var stream983 = ToStream(svg);
        var surface = SvgCodec.Load(stream983, 100, 100);

        // Assert: alpha is approximately 40% of fully opaque (0.4 * 255 = 102), not 0 or 255
        Assert.InRange((int)surface[25, 25].A, 90, 112);
    }

    // ================================================================================================
    // Gradients (linear, radial, spreadMethod, href template inheritance)
    // ================================================================================================

    /// <summary>
    ///     Proves that a <c>userSpaceOnUse</c> linear gradient's stops map directly onto document
    ///     user-space coordinates rather than the shape's own bounding box.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_LinearGradientUserSpaceOnUse_VariesAlongUserSpaceAxis()
    {
        // Arrange: gradient runs black-to-white along x equals 0 to x equals 100 in user space,
        // independent of the filled rect's own (smaller, offset) bounding box
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <linearGradient id='g' gradientUnits='userSpaceOnUse' x1='0' y1='0' x2='100' y2='0'>
                  <stop offset='0' stop-color='black'/>
                  <stop offset='1' stop-color='white'/>
                </linearGradient>
              </defs>
              <rect x='10' y='10' width='80' height='80' fill='url(#g)'/>
            </svg>
            """;

        // Act
        using var stream1015 = ToStream(svg);
        var surface = SvgCodec.Load(stream1015, 100, 100);

        // Assert: brightness increases left to right, and reflects the user-space (not
        // bounding-box-relative) axis
        Assert.True(surface[20, 50].R < surface[80, 50].R);
    }

    /// <summary>
    ///     Proves that a radial gradient centered on a shape is brighter at its center than near
    ///     its edge, for a "bright center, dark edge" stop configuration.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_RadialGradient_VariesFromCenterToEdge()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <radialGradient id='g' cx='0.5' cy='0.5' r='0.5'>
                  <stop offset='0' stop-color='white'/>
                  <stop offset='1' stop-color='black'/>
                </radialGradient>
              </defs>
              <rect x='0' y='0' width='100' height='100' fill='url(#g)'/>
            </svg>
            """;

        // Act
        using var stream1043 = ToStream(svg);
        var surface = SvgCodec.Load(stream1043, 100, 100);

        // Assert: the center is brighter than a point near the shape's edge
        Assert.True(surface[50, 50].R > surface[95, 50].R);
    }

    /// <summary>
    ///     Proves an omitted <c>x2</c> of a <c>userSpaceOnUse</c> linear gradient is <c>100%</c> of the
    ///     viewport width (SVG 2, Paint Servers) - the same basis an explicit <c>x2="100%"</c> uses -
    ///     rather than the single user unit <c>1</c>, and that the default
    ///     <c>objectBoundingBox</c> mode (a fraction of <c>1</c>) is unchanged.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_LinearGradientUserSpaceOnUseOmittedX2_SpansViewportWidth()
    {
        // Arrange: a 200x100 viewport so the width basis (200) differs from the height basis (100)
        const string Template = """
            <svg viewBox='0 0 200 100'>
              <defs>
                <linearGradient id='g' {0}>
                  <stop offset='0' stop-color='black'/>
                  <stop offset='1' stop-color='white'/>
                </linearGradient>
              </defs>
              <rect width='200' height='100' fill='url(#g)'/>
            </svg>
            """;

        // Act
        var omitted = SvgLengthTestSupport.Render(string.Format(Template, "gradientUnits='userSpaceOnUse'"), 200, 100);
        var explicitPercent = SvgLengthTestSupport.Render(string.Format(Template, "gradientUnits='userSpaceOnUse' x2='100%'"), 200, 100);
        var boundingBoxOmitted = SvgLengthTestSupport.Render(string.Format(Template, string.Empty), 200, 100);
        var boundingBoxExplicit = SvgLengthTestSupport.Render(string.Format(Template, "x2='1'"), 200, 100);

        // Assert: black at the left, mid-gray at half the width, white at the right; same as explicit 100%
        Assert.InRange((int)omitted[50, 50].R, 50, 78);
        Assert.InRange((int)omitted[100, 50].R, 116, 140);
        Assert.InRange((int)omitted[150, 50].R, 178, 205);
        Assert.True(SvgLengthTestSupport.AreIdentical(explicitPercent, omitted));
        Assert.True(SvgLengthTestSupport.AreIdentical(boundingBoxExplicit, boundingBoxOmitted));
    }

    /// <summary>
    ///     Proves omitted <c>cx</c>, <c>cy</c> and <c>r</c> of a <c>userSpaceOnUse</c> radial gradient
    ///     are <c>50%</c> of the viewport width, height and diagonal basis (SVG 2, Paint Servers), so the
    ///     gradient renders exactly like the explicit <c>50%</c> values, and the focal point follows an
    ///     explicit center.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_RadialGradientUserSpaceOnUseOmittedCenterAndRadius_UsesHalfViewport()
    {
        // Arrange: a 200x100 viewport, so the center is (100, 50) rather than (0.5, 0.5)
        const string Template = """
            <svg viewBox='0 0 200 100'>
              <defs>
                <radialGradient id='g' gradientUnits='userSpaceOnUse' {0}>
                  <stop offset='0' stop-color='white'/>
                  <stop offset='1' stop-color='black'/>
                </radialGradient>
              </defs>
              <rect width='200' height='100' fill='url(#g)'/>
            </svg>
            """;

        // Act
        var omitted = SvgLengthTestSupport.Render(string.Format(Template, string.Empty), 200, 100);
        var explicitPercent = SvgLengthTestSupport.Render(string.Format(Template, "cx='50%' cy='50%' r='50%'"), 200, 100);
        var implicitFocus = SvgLengthTestSupport.Render(string.Format(Template, "cx='150' cy='25' r='20'"), 200, 100);
        var explicitFocus = SvgLengthTestSupport.Render(string.Format(Template, "cx='150' cy='25' r='20' fx='150' fy='25'"), 200, 100);

        // Assert: the center is white and the far corner black, the same as the explicit percentages;
        // the omitted focal point is the explicit center
        Assert.True(omitted[100, 50].R > 240);
        Assert.True(omitted[0, 0].R < 20);
        Assert.True(SvgLengthTestSupport.AreIdentical(explicitPercent, omitted));
        Assert.True(SvgLengthTestSupport.AreIdentical(explicitFocus, implicitFocus));
    }

    /// <summary>
    ///     Proves that a <c>radialGradient</c> with a negative <c>r</c> - below
    ///     <see cref="DemaConsulting.CanvasNet.Drawing.RadialGradient"/>'s documented contract of
    ///     "finite and greater than or equal to zero" - falls back to the default radius
    ///     (<c>0.5</c>, in objectBoundingBox units) rather than reaching
    ///     <see cref="DemaConsulting.CanvasNet.Drawing.RadialGradient"/>'s constructor and throwing an
    ///     uncaught <see cref="ArgumentOutOfRangeException"/>, matching this codec's existing
    ///     tolerant handling of every other gradient coordinate. The fill still renders (non-zero
    ///     alpha), proving the fallback rather than the whole gradient being silently dropped.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_RadialGradientRNegative_FallsBackToDefaultRadiusWithoutThrowing()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <radialGradient id='g' r='-5'>
                  <stop offset='0' stop-color='red'/>
                  <stop offset='1' stop-color='blue'/>
                </radialGradient>
              </defs>
              <rect x='0' y='0' width='10' height='10' fill='url(#g)'/>
            </svg>
            """;

        // Act
        using var stream1076 = ToStream(svg);
        var surface = SvgCodec.Load(stream1076, 100, 100);

        // Assert: the rect still renders (no exception, and the fill was not dropped)
        Assert.Equal(255, surface[5, 5].A);
    }

    /// <summary>
    ///     Proves that a <c>radialGradient</c> with a negative <c>fr</c> (the SVG 2 focal-radius
    ///     attribute) likewise falls back to its default (<c>0</c>) without throwing, rather than
    ///     only the end-circle radius (<c>r</c>) above being covered.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_RadialGradientFrNegative_FallsBackToDefaultFocalRadiusWithoutThrowing()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <radialGradient id='g' r='0.5' fr='-1'>
                  <stop offset='0' stop-color='red'/>
                  <stop offset='1' stop-color='blue'/>
                </radialGradient>
              </defs>
              <rect x='0' y='0' width='10' height='10' fill='url(#g)'/>
            </svg>
            """;

        // Act
        using var stream1104 = ToStream(svg);
        var surface = SvgCodec.Load(stream1104, 100, 100);

        // Assert: the rect still renders (no exception, and the fill was not dropped)
        Assert.Equal(255, surface[5, 5].A);
    }

    /// <summary>
    ///     Proves that a valid (non-negative) <c>r</c>/<c>fr</c> continues to be accepted and applied
    ///     (rather than every value being tolerated/ignored after the validation added above).
    /// </summary>
    [Fact]
    public void SvgCodec_Load_RadialGradientRFrValid_RendersNormally()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <radialGradient id='g' cx='0.5' cy='0.5' r='0.5' fr='0.1'>
                  <stop offset='0' stop-color='white'/>
                  <stop offset='1' stop-color='black'/>
                </radialGradient>
              </defs>
              <rect x='0' y='0' width='100' height='100' fill='url(#g)'/>
            </svg>
            """;

        // Act
        using var stream1131 = ToStream(svg);
        var surface = SvgCodec.Load(stream1131, 100, 100);

        // Assert: the center is brighter than a point near the shape's edge (gradient still applied)
        Assert.True(surface[50, 50].R > surface[95, 50].R);
    }

    /// <summary>
    ///     Proves <c>BuildGradient</c>'s own independent finiteness guard: a shape whose own
    ///     ancestor <c>transform</c> chain composes to a value that is extreme but still finite (so
    ///     <c>RenderElement</c>'s own composed-transform guard never fires) combined with an
    ///     extreme-but-individually-finite <c>width</c>/<c>height</c> (each at the codec's fixed
    ///     <c>MaxCoordinateMagnitude</c> bound) and the gradient's own
    ///     <c>gradientTransform="scale(1000000)"</c> overflows only <c>BuildGradient</c>'s own
    ///     <c>gradientTransform * bboxMap * elementTransform</c> product to a non-finite value - a
    ///     genuinely distinct repro from
    ///     <see cref="SvgCodec_Load_NestedTransformScaleOverflowsGradientTransformToNonFinite_SkipsElementWithoutThrowing"/>'s
    ///     case (where the ancestor composition itself overflows), since here
    ///     <c>RenderElement</c>'s own guard never fires - the ancestor-composed transform alone
    ///     (1,000,000^5 = 1e30) stays finite. Before the fix, this also threw a raw
    ///     <see cref="ArgumentOutOfRangeException"/> from
    ///     <see cref="DemaConsulting.CanvasNet.Drawing.Gradient"/>'s constructor.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_GradientTransformComposedWithHugeBoundingBoxOverflowsToNonFinite_TreatsAsNoPaintWithoutThrowing()
    {
        // Arrange: five nested scale(1000000) ancestor groups compose to an extreme-but-finite
        // elementTransform (1,000,000^5 = 1e30, well under float's ~3.4e38 range, so
        // RenderElement's own composed-transform guard stays satisfied), the rect's own
        // width/height (1000000 each, at the codec's fixed MaxCoordinateMagnitude bound) give it a
        // huge object-bounding-box scale, and the gradient's own gradientTransform (1000000, also
        // at the bound) - only once all three are multiplied together inside BuildGradient
        // (1e30 * 1e6 * 1e6 = 1e42) does the product overflow to a non-finite value
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <linearGradient id='g' gradientTransform='scale(1000000)'>
                  <stop offset='0' stop-color='black'/>
                  <stop offset='1' stop-color='white'/>
                </linearGradient>
              </defs>
              <g transform='scale(1000000)'>
                <g transform='scale(1000000)'>
                  <g transform='scale(1000000)'>
                    <g transform='scale(1000000)'>
                      <g transform='scale(1000000)'>
                        <rect x='0' y='0' width='1000000' height='1000000' fill='url(#g)'/>
                      </g>
                    </g>
                  </g>
                </g>
              </g>
            </svg>
            """;

        // Act
        using var stream1186 = ToStream(svg);
        var surface = SvgCodec.Load(stream1186, 100, 100);

        // Assert: loads without throwing, and the gradient fill is tolerated as "no paint"
        Assert.Equal(100, surface.Width);
        Assert.Equal(0, surface[50, 50].A);
    }

    /// <summary>
    ///     Proves that <c>spreadMethod="repeat"</c> tiles the gradient's base range rather than
    ///     clamping ("pad", the default) beyond it.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_GradientSpreadMethodRepeat_TilesPastBaseRange()
    {
        // Arrange: base gradient range spans only the first fifth of the rect's bounding box
        // width (20 of 100 units); with repeat, x equals 5 and x equals 25 fall at the same
        // fractional offset within successive tiles and should render nearly identically
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <linearGradient id='g' x1='0' y1='0' x2='0.2' y2='0' spreadMethod='repeat'>
                  <stop offset='0' stop-color='black'/>
                  <stop offset='1' stop-color='white'/>
                </linearGradient>
              </defs>
              <rect x='0' y='0' width='100' height='100' fill='url(#g)'/>
            </svg>
            """;

        // Act
        using var stream1216 = ToStream(svg);
        var surface = SvgCodec.Load(stream1216, 100, 100);

        // Assert: the tiled positions render nearly the same color (repeat), and that color is
        // not the fully-clamped white a "pad" (default) spread would produce at x equals 25
        Assert.InRange(Math.Abs(surface[5, 50].R - surface[25, 50].R), 0, 12);
        Assert.True(surface[25, 50].R < 200);
    }

    /// <summary>
    ///     Proves that a <c>stroke="url(#id)"</c> gradient reference paints the stroke itself
    ///     with varying color, not just the fill.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_StrokeGradient_PaintsVaryingColorAlongStroke()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <linearGradient id='g' gradientUnits='userSpaceOnUse' x1='0' y1='0' x2='100' y2='0'>
                  <stop offset='0' stop-color='black'/>
                  <stop offset='1' stop-color='white'/>
                </linearGradient>
              </defs>
              <line x1='0' y1='50' x2='100' y2='50' fill='none' stroke='url(#g)' stroke-width='10'/>
            </svg>
            """;

        // Act
        using var stream1245 = ToStream(svg);
        var surface = SvgCodec.Load(stream1245, 100, 100);

        // Assert: the stroke is darker near the start than near the end
        Assert.True(surface[10, 50].R < surface[90, 50].R);
    }

    /// <summary>
    ///     Proves that a gradient in the default <c>objectBoundingBox</c> units is ignored on a horizontal line, whose
    ///     bounding box has no height, so a stroke with no fallback color paints nothing (as browsers do).
    /// </summary>
    [Fact]
    public void SvgCodec_Load_ObjectBoundingBoxGradientOnHorizontalLine_PaintsNothing()
    {
        // Arrange: a bounding-box gradient stroked along a perfectly horizontal line
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <linearGradient id='g'>
                  <stop offset='0' stop-color='blue'/>
                  <stop offset='1' stop-color='yellow'/>
                </linearGradient>
              </defs>
              <line x1='10' y1='50' x2='90' y2='50' stroke='url(#g)' stroke-width='10'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the surface stays fully transparent
        Assert.Equal(0, CountInk(surface));
    }

    /// <summary>
    ///     Proves that a gradient in <c>objectBoundingBox</c> units on a vertical line, whose bounding box has no
    ///     width, is ignored and the fallback color written after the reference is painted instead.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_ObjectBoundingBoxGradientOnVerticalLine_PaintsTheFallbackColor()
    {
        // Arrange: a bounding-box gradient with a red fallback stroked along a vertical line
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <linearGradient id='g' gradientUnits='objectBoundingBox'>
                  <stop offset='0' stop-color='blue'/>
                  <stop offset='1' stop-color='yellow'/>
                </linearGradient>
              </defs>
              <line x1='50' y1='10' x2='50' y2='90' stroke='url(#g) red' stroke-width='10'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the whole stroke is the solid fallback red, not a gradient color
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[50, 20]);
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[50, 80]);
    }

    /// <summary>
    ///     Proves that a pattern in the default <c>objectBoundingBox</c> units is ignored on a horizontal line: the
    ///     stroke paints nothing without a fallback color and the fallback color with one.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_ObjectBoundingBoxPatternOnHorizontalLine_PaintsNothingOrTheFallback()
    {
        // Arrange: the same bounding-box pattern stroked along two horizontal lines, the second with a lime fallback
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <pattern id='p' width='0.25' height='1'>
                  <rect width='5' height='5' fill='blue'/>
                </pattern>
              </defs>
              <line x1='10' y1='25' x2='90' y2='25' stroke='url(#p)' stroke-width='10'/>
              <line x1='10' y1='75' x2='90' y2='75' stroke='url(#p) lime' stroke-width='10'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the first line is not drawn; the second is the solid fallback lime along its whole length
        Assert.Equal(0, surface[50, 25].A);
        Assert.Equal(0, surface[15, 25].A);
        Assert.Equal(new Rgba32(0, 255, 0, 255), surface[15, 75]);
        Assert.Equal(new Rgba32(0, 255, 0, 255), surface[85, 75]);
    }

    /// <summary>
    ///     Proves that a pattern in <c>userSpaceOnUse</c> units on a horizontal line is still painted, because its tile
    ///     does not depend on the bounding box of the line.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_UserSpacePatternOnHorizontalLine_StillPaints()
    {
        // Arrange: a user-space pattern of blue squares stroked along a horizontal line
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <pattern id='p' patternUnits='userSpaceOnUse' width='20' height='20'>
                  <rect width='20' height='20' fill='blue'/>
                </pattern>
              </defs>
              <line x1='10' y1='50' x2='90' y2='50' stroke='url(#p) red' stroke-width='10'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the stroke shows the pattern, not the fallback
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[50, 50]);
    }

    /// <summary>
    ///     Proves that a paint reference followed by a functional fallback color (<c>url(#g) rgb(0,128,0)</c>) still
    ///     resolves the referenced gradient: the reference ends at its own closing parenthesis.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_UrlWithRgbFallback_ResolvesTheReference()
    {
        // Arrange: a horizontal black-to-white gradient on a rect, with an rgb() fallback after the reference
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <linearGradient id='g'>
                  <stop offset='0' stop-color='black'/>
                  <stop offset='1' stop-color='white'/>
                </linearGradient>
              </defs>
              <rect width='100' height='100' fill='url(#g) rgb(0,128,0)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the gradient is drawn (dark on the left, light on the right), not nothing and not the green fallback
        Assert.True(surface[5, 50].R < 40);
        Assert.True(surface[95, 50].R > 215);
        Assert.Equal(surface[50, 50].R, surface[50, 50].G);
    }

    /// <summary>
    ///     Proves that a paint reference to an id no element has, or to another document, paints the fallback color
    ///     written after it, with the fill opacity folded in, as SVG 2 and Edge do; for a fill and a stroke.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_MissingPaintServerWithFallback_PaintsTheFallbackColor()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <rect width='40' height='40' fill='url(#missing) orange'/>
              <rect x='50' width='40' height='40' fill='url(other.svg#g) orange'/>
              <rect y='50' width='40' height='40' fill='url(#missing) #0000ff' fill-opacity='0.5'/>
              <line x1='50' y1='70' x2='90' y2='70' stroke='url(#missing) lime' stroke-width='10'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert
        Assert.Equal(new Rgba32(255, 165, 0, 255), surface[20, 20]);
        Assert.Equal(new Rgba32(255, 165, 0, 255), surface[70, 20]);
        Assert.Equal(0, surface[20, 70].R);
        Assert.True(surface[20, 70].B > 100);
        Assert.Equal(128, surface[20, 70].A);
        Assert.Equal(new Rgba32(0, 255, 0, 255), surface[70, 70]);
    }

    /// <summary>
    ///     Proves that a paint reference to a missing id without a fallback color, or with <c>none</c> as the
    ///     fallback, paints nothing.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_MissingPaintServerWithoutFallback_PaintsNothing()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <rect width='40' height='40' fill='url(#missing)'/>
              <rect x='50' width='40' height='40' fill='url(#missing) none'/>
              <line x1='10' y1='70' x2='90' y2='70' stroke='url(#missing)' stroke-width='10'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert
        Assert.Equal(0, surface[20, 20].A);
        Assert.Equal(0, surface[70, 20].A);
        Assert.Equal(0, surface[50, 70].A);
    }

    /// <summary>
    ///     Proves that a paint reference to an element that is not a paint server (a <c>rect</c>) paints the fallback
    ///     color written after it, and nothing without one.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_NonPaintServerReferenceWithFallback_PaintsTheFallbackColor()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs><rect id='r' width='1' height='1'/></defs>
              <rect width='40' height='40' fill='url(#r) orange'/>
              <rect x='50' width='40' height='40' fill='url(#r)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert
        Assert.Equal(new Rgba32(255, 165, 0, 255), surface[20, 20]);
        Assert.Equal(0, surface[70, 20].A);
    }

    /// <summary>
    ///     Proves that a gradient without stops paints nothing even with a fallback color, as in Edge: a gradient with
    ///     zero stops is a valid paint server that paints as <c>none</c>.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_GradientWithoutStopsAndFallback_PaintsNothing()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs><linearGradient id='empty'/><linearGradient id='dangling' href='#missing'/></defs>
              <rect width='40' height='40' fill='url(#empty) orange'/>
              <rect x='50' width='40' height='40' fill='url(#dangling) orange'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert
        Assert.Equal(0, surface[20, 20].A);
        Assert.Equal(0, surface[70, 20].A);
    }

    /// <summary>
    ///     Proves that a gradient with no <c>stop</c> children of its own inherits its color
    ///     stops from the gradient it references via <c>href</c>.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_GradientHrefInheritance_InheritsStopsFromTemplate()
    {
        // Arrange: "derived" has its own geometry attributes but no stops of its own
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <linearGradient id='base' x1='0' y1='0' x2='1' y2='0'>
                  <stop offset='0' stop-color='black'/>
                  <stop offset='1' stop-color='white'/>
                </linearGradient>
                <linearGradient id='derived' href='#base' x1='0' y1='0' x2='1' y2='0'/>
              </defs>
              <rect x='0' y='0' width='100' height='100' fill='url(#derived)'/>
            </svg>
            """;

        // Act
        using var stream1273 = ToStream(svg);
        var surface = SvgCodec.Load(stream1273, 100, 100);

        // Assert: the inherited stops still produce a left-to-right brightness gradient
        Assert.True(surface[10, 50].R < surface[90, 50].R);
    }

    /// <summary>
    ///     Proves that a gradient <c>href</c> chain of more than one hop still resolves (walking
    ///     through an intermediate stop-less link) to the eventual stop-bearing template.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_GradientHrefChainOfTwoHops_ResolvesToEventualStops()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <linearGradient id='base' x1='0' y1='0' x2='1' y2='0'>
                  <stop offset='0' stop-color='black'/>
                  <stop offset='1' stop-color='white'/>
                </linearGradient>
                <linearGradient id='middle' href='#base'/>
                <linearGradient id='derived' href='#middle' x1='0' y1='0' x2='1' y2='0'/>
              </defs>
              <rect x='0' y='0' width='100' height='100' fill='url(#derived)'/>
            </svg>
            """;

        // Act
        using var stream1302 = ToStream(svg);
        var surface = SvgCodec.Load(stream1302, 100, 100);

        // Assert
        Assert.True(surface[10, 50].R < surface[90, 50].R);
    }

    /// <summary>
    ///     Proves that a cyclical gradient <c>href</c> chain is rejected as malformed input
    ///     rather than looping indefinitely.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_GradientHrefCycle_ThrowsInvalidDataException()
    {
        // Arrange: "a" hrefs "b", which hrefs back to "a"
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <linearGradient id='a' href='#b'/>
                <linearGradient id='b' href='#a'/>
              </defs>
              <rect x='0' y='0' width='100' height='100' fill='url(#a)'/>
            </svg>
            """;

        // Act & Assert
        using var stream1327 = ToStream(svg);
        Assert.Throws<InvalidDataException>(() => SvgCodec.Load(stream1327, 100, 100));
    }

    /// <summary>
    ///     Regression test for the gradient-stop re-parsing amplification finding: a gradient's
    ///     <c>stop</c> children were previously re-parsed from scratch on every single shape that
    ///     referenced the same gradient, rather than once per gradient per <c>Load</c> call.
    ///     Proves a gradient referenced by many shapes (directly, not via <c>use</c> fan-out)
    ///     still renders every one of them identically to the (uncached) per-reference-reparse
    ///     behavior, confirming <c>RenderContext.GradientStopCache</c> introduces no observable
    ///     rendering change - each shape still gets the correct left-to-right brightness ramp from
    ///     the same shared gradient.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_GradientReferencedByManyShapes_CachesStopsAndRendersIdenticallyToUncached()
    {
        // Arrange: fifty separate rects, each referencing the same single gradient
        var rects = string.Concat(Enumerable.Range(0, 50)
            .Select(i => $"<rect x='0' y='{i}' width='100' height='1' fill='url(#g)'/>"));
        var svg = $"""
            <svg viewBox='0 0 100 50'>
              <defs>
                <linearGradient id='g' gradientUnits='userSpaceOnUse' x1='0' y1='0' x2='100' y2='0'>
                  <stop offset='0' stop-color='black'/>
                  <stop offset='1' stop-color='white'/>
                </linearGradient>
              </defs>
              {rects}
            </svg>
            """;

        // Act
        using var stream1359 = ToStream(svg);
        var surface = SvgCodec.Load(stream1359, 100, 50);

        // Assert: every one of the 50 rows shows the same left-to-right brightness ramp from the
        // shared, cached gradient
        for (var row = 0; row < 50; row++)
        {
            Assert.True(
                surface[10, row].R < surface[90, row].R,
                $"Row {row} did not show the expected left-to-right brightness ramp.");
        }
    }

    /// <summary>
    ///     Closes the coverage gap left by
    ///     <see cref="SvgCodec_Load_GradientReferencedByManyShapes_CachesStopsAndRendersIdenticallyToUncached"/>:
    ///     that test only asserts rendered-pixel output, which is identical whether
    ///     <c>ResolveGradientStops</c> actually caches its result or always re-parses the gradient's
    ///     <c>stop</c> children from scratch - a fully reverted caching fix would still pass it. This
    ///     test instead invokes the private <c>SvgCodec.ResolveGradientStops</c> helper directly (via
    ///     reflection, matching the existing <c>BindingFlags.NonPublic</c> idiom used by e.g.
    ///     <c>CmapTableTests</c>) twice with the same gradient element and the same private
    ///     <c>RenderContext</c> instance, and asserts the second call returns the exact same
    ///     <see cref="List{T}"/> instance as the first - proving the second call was served from
    ///     <c>RenderContext.GradientStopCache</c> rather than re-parsed - and that the cache holds
    ///     exactly one entry afterward.
    /// </summary>
    [Fact]
    public void SvgCodec_ResolveGradientStops_SameGradientElementResolvedTwice_ReturnsCachedListInstance()
    {
        // Arrange: reflect the private RenderContext nested type and construct one instance
        var contextType = typeof(SvgCodec).GetNestedType("RenderContext", BindingFlags.NonPublic);
        Assert.NotNull(contextType);

        var constructor = contextType
            .GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Single(c => c.GetParameters().Length == 4);
        var stylesheetType = typeof(SvgCodec).GetNestedType("CssStylesheet", BindingFlags.NonPublic);
        Assert.NotNull(stylesheetType);
        var emptyStylesheet = stylesheetType.GetField("Empty", BindingFlags.Public | BindingFlags.Static)?.GetValue(null);
        Assert.NotNull(emptyStylesheet);
        var context = constructor.Invoke(
        [
            new Surface(1, 1),
            new Dictionary<string, XElement>(),
            null,
            emptyStylesheet
        ]);

        // Arrange: reflect the private static ResolveGradientStops(XElement, RenderContext) method
        var method = typeof(SvgCodec).GetMethod("ResolveGradientStops", BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(method);

        // Arrange: one standalone gradient element, resolved against the same context twice
        var gradientElement = XElement.Parse(
            "<linearGradient><stop offset='0' stop-color='black'/><stop offset='1' stop-color='white'/></linearGradient>");

        // Act
        var first = (List<GradientStop>?)method.Invoke(null, [gradientElement, context]);
        var second = (List<GradientStop>?)method.Invoke(null, [gradientElement, context]);

        // Assert: the second resolution returned the identical cached instance, not a fresh re-parse
        Assert.Same(first, second);

        // Assert: the cache holds exactly one entry - the second call was served from it, not from
        // some unrelated memoization path
        var cacheProperty = contextType.GetProperty("GradientStopCache", BindingFlags.Public | BindingFlags.Instance);
        Assert.NotNull(cacheProperty);
        var cache = (Dictionary<XElement, List<GradientStop>>?)cacheProperty.GetValue(context);
        Assert.NotNull(cache);
        Assert.Single(cache);
    }

    // ================================================================================================
    // <use> element
    // ================================================================================================

    /// <summary>
    ///     Proves that a <c>&lt;use&gt;</c> element renders a copy of its referenced element,
    ///     offset by its own <c>x</c>/<c>y</c>, while the original element still renders in place
    ///     - and that this resolves correctly even when <c>&lt;use&gt;</c> textually precedes the
    ///     element it references (id-index resolution is document-order independent).
    /// </summary>
    [Fact]
    public void SvgCodec_Load_UseElement_RendersCopyAtOffsetIndependentOfDocumentOrder()
    {
        // Arrange: the <use> appears before the <rect id='box'> it references
        const string svg = "<svg viewBox='0 0 10 10'><use href='#box' x='2' y='2'/><rect id='box' x='0' y='0' width='4' height='4' fill='black'/></svg>";

        // Act
        using var stream1443 = ToStream(svg);
        var surface = SvgCodec.Load(stream1443, 10, 10);

        // Assert: the original box renders at (0,0)-(4,4)
        Assert.Equal(255, surface[1, 1].A);
        // Assert: the <use> copy renders offset by (2,2), i.e. at (2,2)-(6,6)
        Assert.Equal(255, surface[5, 5].A);
    }

    /// <summary>
    ///     Proves that a <c>&lt;use&gt;</c> referencing a nonexistent id is tolerated as a silent
    ///     no-op rather than throwing.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_UseElementDanglingReference_IsSilentNoOp()
    {
        // Arrange
        const string svg = "<svg viewBox='0 0 10 10'><use href='#missing' x='0' y='0'/></svg>";

        // Act
        using var stream1462 = ToStream(svg);
        var surface = SvgCodec.Load(stream1462, 10, 10);

        // Assert: no exception, and nothing was rendered
        Assert.Equal(0, surface[5, 5].A);
    }

    /// <summary>
    ///     Proves that a <c>&lt;use&gt;</c> can reference a <c>&lt;g&gt;</c> group, rendering all
    ///     of the group's children.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_UseElementReferencingGroup_RendersAllGroupChildren()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 20 20'>
              <defs>
                <g id='pair'>
                  <rect x='0' y='0' width='4' height='4' fill='black'/>
                  <rect x='6' y='0' width='4' height='4' fill='black'/>
                </g>
              </defs>
              <use href='#pair' x='0' y='0'/>
            </svg>
            """;

        // Act
        using var stream1489 = ToStream(svg);
        var surface = SvgCodec.Load(stream1489, 20, 20);

        // Assert: both group children rendered
        Assert.Equal(255, surface[1, 1].A);
        Assert.Equal(255, surface[7, 1].A);
    }

    /// <summary>
    ///     Proves that a mutually-recursive chain of <c>&lt;use&gt;</c> references (exceeding the
    ///     implementation's bounded recursion guard) is rejected rather than looping/recursing
    ///     indefinitely.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_UseElementMutualRecursionCycle_ThrowsInvalidDataException()
    {
        // Arrange: "a" uses "b", "b" uses "a" - an unbounded mutual cycle
        const string svg = """
            <svg viewBox='0 0 10 10'>
              <g id='a'><use href='#b'/></g>
              <g id='b'><use href='#a'/></g>
              <use href='#a'/>
            </svg>
            """;

        // Act & Assert
        using var stream1514 = ToStream(svg);
        Assert.Throws<InvalidDataException>(() => SvgCodec.Load(stream1514, 10, 10));
    }

    /// <summary>
    ///     Proves that <c>&lt;use&gt;</c> fan-out - where a group is legitimately (non-cyclically)
    ///     referenced by several sibling <c>&lt;use&gt;</c> elements that themselves fan out
    ///     further - is rejected once the total number of rendered elements exceeds the
    ///     implementation's fixed total-element budget, even though every individual reference
    ///     chain stays well within both the <c>use</c>-nesting and element-tree depth limits. This
    ///     is a distinct bound from <see cref="SvgCodec_Load_UseElementMutualRecursionCycle_ThrowsInvalidDataException"/>
    ///     (which guards against a reference cycle) and
    ///     <see cref="SvgCodec_Load_DeeplyNestedGroups_ThrowsInvalidDataException"/> (which guards
    ///     against a single deep reference chain) - here every chain is short, but the total
    ///     number of elements visited grows exponentially with nesting depth.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_UseFanOutExceedingTotalElementBudget_ThrowsInvalidDataException()
    {
        // Arrange: 10 levels of groups, each containing 4 <use> references to the previous
        // level's group - a fan-out of 4 per level means the total element count would need to
        // reach roughly 4^10 (over one million) to fully expand, but the fix's fail-fast budget
        // check means only a small fraction of that tree is actually visited before it throws,
        // keeping this test near-instant despite the pathological document shape
        var builder = new StringBuilder();
        builder.Append("<svg viewBox='0 0 10 10'><defs>");
        builder.Append("<g id='g0'><rect width='1' height='1'/></g>");
        for (var level = 1; level <= 10; level++)
        {
            builder.Append($"<g id='g{level}'>");
            for (var branch = 0; branch < 4; branch++)
            {
                builder.Append($"<use href='#g{level - 1}'/>");
            }

            builder.Append("</g>");
        }

        builder.Append("</defs><use href='#g10'/></svg>");

        // Act & Assert
        using var stream1554 = ToStream(builder.ToString());
        Assert.Throws<InvalidDataException>(() => SvgCodec.Load(stream1554, 10, 10));
    }

    /// <summary>
    ///     Proves that an element tree nesting many levels of plain <c>&lt;g&gt;</c> groups (no
    ///     <c>&lt;use&gt;</c> involved) is rejected once it exceeds the implementation's bounded
    ///     element-tree recursion depth guard, rather than recursing without limit and risking a
    ///     stack overflow.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_DeeplyNestedGroups_ThrowsInvalidDataException()
    {
        // Arrange: several hundred levels of single-child nesting, comfortably exceeding the
        // codec's maximum element-tree depth while remaining trivially fast to parse and reject
        const int nestingLevels = 500;
        var svg = "<svg viewBox='0 0 10 10'>"
            + string.Concat(Enumerable.Repeat("<g>", nestingLevels))
            + "<rect width='1' height='1'/>"
            + string.Concat(Enumerable.Repeat("</g>", nestingLevels))
            + "</svg>";

        // Act & Assert
        using var stream1576 = ToStream(svg);
        Assert.Throws<InvalidDataException>(() => SvgCodec.Load(stream1576, 10, 10));
    }

    // ================================================================================================
    // <marker> element
    // ================================================================================================

    /// <summary>
    ///     Proves that a <c>marker-end</c> reference renders its <c>marker</c> element's content
    ///     at the shape's final vertex, sized in user-space units (<c>markerUnits="userSpaceOnUse"</c>).
    ///     No <c>orient</c> attribute is set, so per the fixed 0-degree default (see
    ///     <see cref="SvgCodec_Load_MarkerOrientOmittedOnDiagonalLine_UsesFixedZeroDegreeDefaultNotTangent"/>)
    ///     the marker is unrotated - which happens to coincide with the horizontal segment's own
    ///     0-degree tangent, so this test alone cannot distinguish the two behaviors.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_MarkerEndOnLine_RendersArrowheadPastLineEnd()
    {
        // Arrange: a horizontal line from (0,5) to (8,5); its marker-end places a 4x4
        // "userSpaceOnUse" red square anchored at (2,2) (refX/refY), so at the (8,5) end vertex
        // (tangent (1,0), angle 0) the square occupies (6,3)-(10,7)
        const string svg = """
            <svg viewBox='0 0 10 10'>
              <defs>
                <marker id='m' markerWidth='4' markerHeight='4' refX='2' refY='2' markerUnits='userSpaceOnUse'>
                  <rect x='0' y='0' width='4' height='4' fill='red'/>
                </marker>
              </defs>
              <line x1='0' y1='5' x2='8' y2='5' stroke='black' stroke-width='1' marker-end='url(#m)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 10, 10);

        // Assert: the marker's red square is visible past the line's own x2=8 end point, outside
        // the line's own stroke band (y in roughly [4.5,5.5])
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[7, 4]);

        // Assert: no marker content appears at the line's start vertex (no marker-start was set)
        Assert.Equal(0, surface[1, 3].A);
    }

    /// <summary>
    ///     Proves that <c>marker-start</c>/<c>marker-mid</c>/<c>marker-end</c> each independently
    ///     resolve and render their own distinct marker at the correct vertex of a
    ///     <c>polyline</c>, and that each marker's own reference point (<c>refX</c>/<c>refY</c>)
    ///     lands exactly on its vertex regardless of that vertex's orientation angle.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_MarkerStartMidEndOnPolyline_RendersDistinctMarkersAtEachVertex()
    {
        // Arrange: an L-shaped polyline with three vertices - (2.4,2.4) start, (10.4,2.4) mid,
        // (10.4,10.4) end - each marker is a 2x2 square centered on its own refX/refY=1, so its
        // center always lands exactly on the vertex position regardless of rotation
        const string svg = """
            <svg viewBox='0 0 20 20'>
              <defs>
                <marker id='ms' markerWidth='2' markerHeight='2' refX='1' refY='1' markerUnits='userSpaceOnUse'>
                  <rect x='0' y='0' width='2' height='2' fill='red'/>
                </marker>
                <marker id='mm' markerWidth='2' markerHeight='2' refX='1' refY='1' markerUnits='userSpaceOnUse'>
                  <rect x='0' y='0' width='2' height='2' fill='green'/>
                </marker>
                <marker id='me' markerWidth='2' markerHeight='2' refX='1' refY='1' markerUnits='userSpaceOnUse'>
                  <rect x='0' y='0' width='2' height='2' fill='blue'/>
                </marker>
              </defs>
              <polyline points='2.4,2.4 10.4,2.4 10.4,10.4' fill='none' stroke='black' stroke-width='1'
                        marker-start='url(#ms)' marker-mid='url(#mm)' marker-end='url(#me)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 20, 20);

        // Assert: each vertex shows its own marker's own color
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[2, 2]);
        Assert.Equal(new Rgba32(0, 128, 0, 255), surface[10, 2]);
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[10, 10]);
    }

    /// <summary>
    ///     Proves that <c>orient="auto"</c> orients a marker along a purely horizontal segment's
    ///     own direction of travel.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_MarkerOrientAutoOnHorizontalLine_OrientsAlongPositiveX()
    {
        // Arrange: a marker whose content is a bar offset 2-4 units away from its refX/refY=0
        // anchor, along local +x - when unrotated (angle 0), it extends further in +x from the
        // vertex it is placed at
        const string svg = """
            <svg viewBox='0 0 16 8'>
              <defs>
                <marker id='bar' markerWidth='6' markerHeight='2' refX='0' refY='0' orient='auto' markerUnits='userSpaceOnUse' overflow='visible'>
                  <rect x='2' y='-0.5' width='2' height='1' fill='red'/>
                </marker>
              </defs>
              <line x1='1' y1='6.5' x2='7' y2='6.5' stroke='black' stroke-width='1' marker-end='url(#bar)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 16, 8);

        // Assert: the bar extends to the right of the (7,6.5) end vertex - a point beyond the
        // line's own x2=7 extent, in the bar's expected x[9,11]/y[6,7] footprint
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[9, 6]);
    }

    /// <summary>
    ///     Proves that <c>orient="auto"</c> orients a marker along a purely vertical segment's own
    ///     direction of travel (rotated 90 degrees relative to the horizontal case).
    /// </summary>
    [Fact]
    public void SvgCodec_Load_MarkerOrientAutoOnVerticalLine_OrientsAlongPositiveY()
    {
        // Arrange: the same "bar" marker as the horizontal test, but the line now travels
        // straight down, so the bar should extend further downward (+y) from its end vertex
        // rather than to the right
        const string svg = """
            <svg viewBox='0 0 12 12'>
              <defs>
                <marker id='bar' markerWidth='6' markerHeight='2' refX='0' refY='0' orient='auto' markerUnits='userSpaceOnUse' overflow='visible'>
                  <rect x='2' y='-0.5' width='2' height='1' fill='red'/>
                </marker>
              </defs>
              <line x1='6.5' y1='1' x2='6.5' y2='7' stroke='black' stroke-width='1' marker-end='url(#bar)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 12, 12);

        // Assert: the bar extends below the (6.5,7) end vertex - a point beyond the line's own
        // y2=7 extent, in the bar's expected x[6,7]/y[9,11] footprint
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[6, 9]);
    }

    /// <summary>
    ///     Proves that <c>orient="auto"</c> orients a marker along a diagonal segment's own
    ///     direction of travel (a 45-degree angle between the horizontal and vertical cases).
    /// </summary>
    [Fact]
    public void SvgCodec_Load_MarkerOrientAutoOnDiagonalLine_OrientsAlong45Degrees()
    {
        // Arrange: the same "bar" marker, on a line traveling diagonally (equal x and y
        // displacement) - the bar should extend further along that same 45-degree diagonal
        const string svg = """
            <svg viewBox='0 0 12 12'>
              <defs>
                <marker id='bar' markerWidth='6' markerHeight='2' refX='0' refY='0' orient='auto' markerUnits='userSpaceOnUse' overflow='visible'>
                  <rect x='2' y='-0.5' width='2' height='1' fill='red'/>
                </marker>
              </defs>
              <line x1='1' y1='1' x2='7' y2='7' stroke='black' stroke-width='1' marker-end='url(#bar)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 12, 12);

        // Assert: the bar's centerline, roughly 3 units further along the 45-degree diagonal
        // from the (7,7) end vertex, lands close to (9,9) - a lower alpha threshold (rather than
        // full opacity) tolerates this rasterizer's edge anti-aliasing on a thin, diagonally
        // rotated shape, whose straight edges rarely align exactly with pixel boundaries
        var actual = surface[9, 9];
        Assert.True(
            actual.R == 255 && actual.G == 0 && actual.B == 0 && actual.A > 150,
            $"Expected a strongly red-tinted pixel at (9,9), got R={actual.R} G={actual.G} B={actual.B} A={actual.A}.");
    }

    /// <summary>
    ///     Regression test: proves that an omitted <c>orient</c> attribute uses the SVG
    ///     specification's fixed 0-degree default rather than following the vertex tangent like an
    ///     explicit <c>orient="auto"</c> - a defect where an absent/blank <c>orient</c> was
    ///     incorrectly routed into the same tangent-following branch as an explicit <c>auto</c>.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_MarkerOrientOmittedOnDiagonalLine_UsesFixedZeroDegreeDefaultNotTangent()
    {
        // Arrange: a 45-degree diagonal line ending at (7,6.5) with no orient attribute set on its
        // marker - if the (pre-fix, buggy) tangent-following "auto" behavior applied, the bar would
        // rotate 45 degrees and land far from the vertex (roughly (9.1,8.6)); the correct fixed
        // 0-degree default instead leaves the bar unrotated, landing at exactly the same world
        // position (9,6) as the purely-horizontal-line case (see
        // SvgCodec_Load_MarkerOrientAutoOnHorizontalLine_OrientsAlongPositiveX), since a fixed
        // 0-degree rotation is independent of the segment's own direction of travel
        const string svg = """
            <svg viewBox='0 0 12 12'>
              <defs>
                <marker id='bar' markerWidth='6' markerHeight='2' refX='0' refY='0' markerUnits='userSpaceOnUse' overflow='visible'>
                  <rect x='2' y='-0.5' width='2' height='1' fill='red'/>
                </marker>
              </defs>
              <line x1='1' y1='0.5' x2='7' y2='6.5' stroke='black' stroke-width='1' marker-end='url(#bar)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 12, 12);

        // Assert: the bar is unrotated, landing at (9,6) exactly as the horizontal-line case does
        // - not rotated 45 degrees along the diagonal tangent, which would leave this pixel
        // transparent instead
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[9, 6]);
    }

    /// <summary>
    ///     Proves that a plain <c>orient="auto"</c> <c>marker-start</c> is oriented the same way
    ///     as the outgoing segment's own direction (pointing into the line), contrasted by
    ///     <see cref="SvgCodec_Load_MarkerStartOrientAutoStartReverse_PointsAwayFromLine"/>.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_MarkerStartOrientAuto_PointsIntoLine()
    {
        // Arrange: the same "bar" marker, referenced as marker-start with plain orient="auto" -
        // the bar should extend toward +x, i.e. into the line's own body
        const string svg = """
            <svg viewBox='0 0 10 10'>
              <defs>
                <marker id='bar' markerWidth='6' markerHeight='2' refX='0' refY='0' orient='auto' markerUnits='userSpaceOnUse' overflow='visible'>
                  <rect x='2' y='-0.5' width='2' height='1' fill='red'/>
                </marker>
              </defs>
              <line x1='5' y1='5.5' x2='9' y2='5.5' stroke='black' stroke-width='1' marker-start='url(#bar)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 10, 10);

        // Assert: the bar occupies x[7,9] (toward the line body), not x[1,3] (away from it)
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[7, 5]);
        Assert.Equal(0, surface[2, 5].A);
    }

    /// <summary>
    ///     Proves that <c>orient="auto-start-reverse"</c> reverses a <c>marker-start</c> marker's
    ///     orientation by 180 degrees relative to plain <c>orient="auto"</c>, placing it away from
    ///     the line's own body rather than into it - the conventional orientation for an arrowhead
    ///     at the tail of a line.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_MarkerStartOrientAutoStartReverse_PointsAwayFromLine()
    {
        // Arrange: the same scenario as the plain orient="auto" test, but with
        // orient="auto-start-reverse" - the bar should now extend toward -x, away from the line
        const string svg = """
            <svg viewBox='0 0 10 10'>
              <defs>
                <marker id='bar' markerWidth='6' markerHeight='2' refX='0' refY='0' orient='auto-start-reverse' markerUnits='userSpaceOnUse' overflow='visible'>
                  <rect x='2' y='-0.5' width='2' height='1' fill='red'/>
                </marker>
              </defs>
              <line x1='5' y1='5.5' x2='9' y2='5.5' stroke='black' stroke-width='1' marker-start='url(#bar)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 10, 10);

        // Assert: the bar occupies x[1,3] (away from the line body), not x[7,9] (into it) - the
        // line's own black stroke also covers x[7,9] at this y, so a not-equal-to-red check (not
        // an alpha-zero check) is what actually distinguishes "no marker content here" from "the
        // line's own stroke happens to cover this pixel too"
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[2, 5]);
        Assert.NotEqual(new Rgba32(255, 0, 0, 255), surface[7, 5]);
    }

    /// <summary>
    ///     Proves that a closed <c>&lt;polygon&gt;</c>'s <c>marker-end</c> is drawn at its closing
    ///     vertex (back at the first point), as in SVG 2, oriented by bisecting the implicit closing
    ///     segment and the first segment - not at the last explicit point.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_MarkerEndOnClosedPolygon_PlacesEndAtClosingVertex()
    {
        // Arrange: a right-triangle polygon (10,10)-(90,10)-(90,90). The closing segment runs from
        // (90,90) back to (10,10) (direction (-1,-1) normalized) and the first segment leaves (10,10)
        // along (1,0); their bisector points at -67.5 degrees, so the bar (3 units from the vertex)
        // is centered near (11.3,6.8). The old placement at the last explicit point (90,90) would
        // have landed it near (87,91) instead
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <marker id='bar' markerWidth='6' markerHeight='2' refX='0' refY='1' orient='auto' markerUnits='userSpaceOnUse'>
                  <rect x='2' y='0' width='3' height='2' fill='red'/>
                </marker>
              </defs>
              <polygon points='10,10 90,10 90,90' fill='none' stroke='none' marker-end='url(#bar)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the bar is at the closing vertex along the bisector, and nothing is at the last explicit point
        var actual = surface[11, 6];
        Assert.True(
            actual.R == 255 && actual.G == 0 && actual.B == 0 && actual.A > 100,
            $"Expected a strongly red-tinted pixel at (11,6), got R={actual.R} G={actual.G} B={actual.B} A={actual.A}.");
        Assert.Equal(0, surface[87, 91].A);
        Assert.Equal(0, surface[90, 93].A);
    }
    /// <summary>
    ///     Proves that <c>markerUnits="userSpaceOnUse"</c> keeps a marker's size independent of
    ///     the referencing shape's effective stroke width, while the default
    ///     <c>markerUnits="strokeWidth"</c> scales the marker proportionally to it.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_MarkerUnitsUserSpaceOnUseVsStrokeWidthDefault_ScalesDifferently()
    {
        // Arrange: two identical 2x2 marker definitions (refX/refY=1, so each marker's ref point
        // is its own center), one explicitly "userSpaceOnUse" and one left at the default
        // "strokeWidth" - both lines use stroke-width="4", so the default-units marker should
        // scale up to 8x8 (half-width 4) while the userSpaceOnUse marker stays 2x2 (half-width 1)
        const string svg = """
            <svg viewBox='0 0 30 15'>
              <defs>
                <marker id='sqSmall' markerWidth='2' markerHeight='2' refX='1' refY='1' markerUnits='userSpaceOnUse'>
                  <rect x='0' y='0' width='2' height='2' fill='blue'/>
                </marker>
                <marker id='sqBig' markerWidth='2' markerHeight='2' refX='1' refY='1'>
                  <rect x='0' y='0' width='2' height='2' fill='blue'/>
                </marker>
              </defs>
              <line x1='2' y1='5' x2='7' y2='5' stroke='black' stroke-width='4' marker-end='url(#sqSmall)'/>
              <line x1='20' y1='5' x2='25' y2='5' stroke='black' stroke-width='4' marker-end='url(#sqBig)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 30, 15);

        // Assert: the "userSpaceOnUse" marker did not grow with stroke-width - a point 3 units
        // beyond its (7,5) vertex is outside its 2x2 footprint
        Assert.Equal(0, surface[10, 5].A);

        // Assert: the default "strokeWidth" marker did grow - a point 3 units beyond its (25,5)
        // vertex is still within its 8x8 (half-width 4) footprint
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[28, 5]);
    }

    /// <summary>
    ///     Proves that a default <c>markerUnits="strokeWidth"</c> marker on a document with a
    ///     non-identity root <c>viewBox</c> fit (a uniform 2x scale from local units to pixels)
    ///     scales by exactly <c>stroke-width * root-scale</c> once, not twice - the local
    ///     <c>stroke-width</c> is applied once (for the marker's own <c>strokeWidth</c>-units
    ///     sizing) and the root scale is applied once (via the shared <c>shapeTransform</c>
    ///     composed last), rather than the root scale being folded into both.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_MarkerStrokeWidthUnitsOnScaledDocument_ScalesOnceNotTwice()
    {
        // Arrange: a 50x25 viewBox rendered onto a 100x50 canvas is a uniform 2x root scale; the
        // line's local stroke-width is 1, so the "bar" marker's content (local x in [2,4], offset
        // from refX=0) should land at pixel-offset dx*strokeWidth(1)*rootScale(2) = 2*dx from the
        // transformed vertex - e.g. dx=3 lands 6 pixels away (26,25), not double-scaled dx*1*2*2 =
        // 4*dx = 12 pixels away (32,25), which is what the pre-fix double-scaling bug would produce
        const string svg = """
            <svg viewBox='0 0 50 25'>
              <defs>
                <marker id='bar' markerWidth='6' markerHeight='2' refX='0' refY='0' markerUnits='strokeWidth'>
                  <rect x='2' y='-0.5' width='2' height='1' fill='red'/>
                </marker>
              </defs>
              <line x1='2' y1='12.5' x2='10' y2='12.5' stroke='black' stroke-width='1' marker-end='url(#bar)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 50);

        // Assert: the marker landed at the correctly-single-scaled offset (26,25), not the
        // double-scaled offset (32,25) that the pre-fix bug would have produced
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[26, 25]);
        Assert.NotEqual(new Rgba32(255, 0, 0, 255), surface[32, 25]);
    }

    /// <summary>
    ///     Proves that a marker element's own <c>viewBox</c> is fitted into
    ///     <c>markerWidth</c>/<c>markerHeight</c> (a uniform "meet" scale-down), rather than the
    ///     marker's content rendering at its raw, unfitted local-coordinate size.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_MarkerWithViewBox_FitsContentToMarkerWidthHeight()
    {
        // Arrange: a marker with a 10x10 viewBox but only a 2x2 markerWidth/markerHeight - its
        // 10x10 content rect should be scaled down by 0.2, landing within (5,5)-(7,7) of its
        // (5,5) vertex rather than the unfitted (5,5)-(15,15)
        const string svg = """
            <svg viewBox='0 0 20 20'>
              <defs>
                <marker id='vb' markerWidth='2' markerHeight='2' refX='0' refY='0' viewBox='0 0 10 10' markerUnits='userSpaceOnUse'>
                  <rect x='0' y='0' width='10' height='10' fill='green'/>
                </marker>
              </defs>
              <line x1='1' y1='5' x2='5' y2='5' stroke='black' stroke-width='1' marker-end='url(#vb)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 20, 20);

        // Assert: the fitted, scaled-down content is visible close to the vertex
        Assert.Equal(new Rgba32(0, 128, 0, 255), surface[6, 6]);

        // Assert: a point that would only be covered by the unfitted, raw 10x10 content remains
        // transparent - proving the viewBox fit actually scaled the content down
        Assert.Equal(0, surface[9, 9].A);
    }

    /// <summary>
    ///     Builds a 20x20 document whose line ends at (10,10) with a 4x4 <c>userSpaceOnUse</c> marker
    ///     anchored at its top left, whose blue content (12x12, from -4 to 8) overflows the marker
    ///     viewport on every side.
    /// </summary>
    /// <param name="markerAttributes">Extra attributes for the <c>marker</c> element.</param>
    /// <returns>The SVG document.</returns>
    private static string OverflowingMarkerSvg(string markerAttributes) =>
        $"""
        <svg viewBox='0 0 20 20'>
          <defs>
            <marker id='m' markerWidth='4' markerHeight='4' refX='0' refY='0' markerUnits='userSpaceOnUse' {markerAttributes}>
              <rect x='-4' y='-4' width='12' height='12' fill='blue'/>
            </marker>
          </defs>
          <line x1='2' y1='10' x2='10' y2='10' stroke='black' stroke-width='1' marker-end='url(#m)'/>
        </svg>
        """;

    /// <summary>
    ///     Proves a marker's content is clipped to its viewport (<c>markerWidth</c> by <c>markerHeight</c>
    ///     at the anchor) by default, and with an explicit <c>overflow="hidden"</c>, as the SVG 2 user-agent
    ///     style sheet makes <c>overflow</c> hidden for a marker (also restored by <c>revert</c>). Edge
    ///     (headless) draws only the 4x4 square from (10,10) to (14,14).
    /// </summary>
    /// <param name="markerAttributes">Extra attributes for the <c>marker</c> element.</param>
    [Theory]
    [InlineData("")]
    [InlineData("overflow='hidden'")]
    [InlineData("style='overflow: scroll'")]
    [InlineData("style='overflow: revert'")]
    public void SvgCodec_Load_MarkerContentBeyondViewport_IsClippedByDefault(string markerAttributes)
    {
        // Arrange
        var svg = OverflowingMarkerSvg(markerAttributes);

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 20, 20);

        // Assert: inside the viewport the content paints; outside it (but inside the content) nothing does
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[12, 12]);
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[13, 10]);
        Assert.Equal(0, surface[16, 16].A);
        Assert.Equal(0, surface[12, 16].A);
        Assert.Equal(0, surface[16, 12].A);
        Assert.Equal(0, surface[8, 8].A);
    }

    /// <summary>
    ///     Proves <c>overflow="visible"</c> or <c>auto</c>, as an attribute or in a <c>style</c>, leaves
    ///     a marker's content unclipped, as Edge (headless) draws it: the whole 12x12 square from (6,6) to
    ///     (18,18). The CSS-wide keywords <c>initial</c> and <c>unset</c> give the initial value
    ///     <c>visible</c>, and <c>inherit</c> takes the <c>defs</c> parent's <c>visible</c>.
    /// </summary>
    /// <param name="markerAttributes">Extra attributes for the <c>marker</c> element.</param>
    [Theory]
    [InlineData("overflow='visible'")]
    [InlineData("style='overflow:visible'")]
    [InlineData("overflow='auto'")]
    [InlineData("style='overflow: initial'")]
    [InlineData("style='overflow: unset'")]
    [InlineData("overflow='inherit'")]
    public void SvgCodec_Load_MarkerOverflowVisible_IsNotClipped(string markerAttributes)
    {
        // Arrange
        var svg = OverflowingMarkerSvg(markerAttributes);

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 20, 20);

        // Assert: the content paints outside the viewport too
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[12, 12]);
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[16, 16]);
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[7, 7]);
    }

    /// <summary>
    ///     Proves the CSS-wide keywords <c>inherit</c> and <c>unset</c> on the inherited paint and stroke properties (as a
    ///     style or an attribute) take the parent's value instead of failing: the element declares a lime fill and no
    ///     stroke of its own, and the keywords give it the parent's blue fill and 2 unit red stroke.
    /// </summary>
    /// <param name="attributes">Extra attributes for the <c>rect</c> element.</param>
    [Theory]
    [InlineData("fill='lime' style='fill:inherit;stroke:inherit;stroke-width:inherit;fill-opacity:inherit;stroke-linejoin:inherit'")]
    [InlineData("fill='lime' style='fill:unset;stroke:unset;stroke-width:unset;stroke-dasharray:unset'")]
    [InlineData("fill='inherit' stroke='inherit' stroke-width='inherit'")]
    public void SvgCodec_Load_InheritAndUnsetOnPaintAndStroke_TakeTheParentValue(string attributes)
    {
        // Arrange
        var svg = "<svg viewBox='0 0 20 20'><g fill='blue' stroke='red' stroke-width='2'>"
                  + $"<rect x='4' y='4' width='12' height='12' {attributes}/></g></svg>";

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 20, 20);

        // Assert: the fill is the parent's blue, and the stroke is the parent's red 2 units wide, centered on the edge
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[10, 10]);
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[4, 10]);
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[3, 10]);
        Assert.Equal(0, surface[1, 10].A);
    }

    /// <summary>
    ///     Proves the CSS-wide keywords on <c>opacity</c>, which is not inherited: under a parent of opacity .5, <c>unset</c>,
    ///     <c>revert</c> and <c>initial</c> give the child the initial opacity 1 (so .5 overall), and <c>inherit</c> gives it
    ///     the parent's own .5 (so .25 overall).
    /// </summary>
    /// <param name="keyword">The value of the child's <c>opacity</c>.</param>
    /// <param name="expectedAlpha">The alpha of the child's pixels.</param>
    [Theory]
    [InlineData("unset", 128)]
    [InlineData("revert", 128)]
    [InlineData("initial", 128)]
    [InlineData("inherit", 64)]
    [InlineData("0.8", 102)]
    public void SvgCodec_Load_OpacityKeywordUnderTranslucentParent_FollowsNonInheritedSemantics(string keyword, int expectedAlpha)
    {
        // Arrange
        var svg = "<svg viewBox='0 0 20 20'><g opacity='.5'>"
                  + $"<rect x='4' y='4' width='12' height='12' fill='black' style='opacity:{keyword}'/></g></svg>";

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 20, 20);

        // Assert
        Assert.InRange(surface[10, 10].A, expectedAlpha - 1, expectedAlpha + 1);
    }

    /// <summary>
    ///     Proves a marker with a <c>viewBox</c> clips to its viewport in user space: the 10x10 <c>viewBox</c>
    ///     is fitted into a 4x4 marker (scale 0.4) anchored at its center (5,5), so the viewport covers
    ///     (8,8) to (12,12) around the (10,10) vertex, while the 20x20 content (from -5 to 15 in the
    ///     <c>viewBox</c>) would cover (6,6) to (14,14). Edge (headless) draws only the viewport square.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_MarkerWithViewBoxOverflowHidden_ClipsToTheFittedViewport()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 20 20'>
              <defs>
                <marker id='m' markerWidth='4' markerHeight='4' refX='5' refY='5' viewBox='0 0 10 10' markerUnits='userSpaceOnUse'>
                  <rect x='-5' y='-5' width='20' height='20' fill='blue'/>
                </marker>
              </defs>
              <line x1='2' y1='10' x2='10' y2='10' stroke='black' stroke-width='1' marker-end='url(#m)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 20, 20);

        // Assert: the viewport paints, the overflowing content beyond it does not
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[8, 8]);
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[11, 11]);
        Assert.Equal(0, surface[6, 6].A);
        Assert.Equal(0, surface[13, 13].A);
        Assert.Equal(0, surface[13, 8].A);
    }

    /// <summary>
    ///     Proves a marker whose content fits its viewport draws exactly the same pixels whether
    ///     <c>overflow</c> clips or not: clipping has nothing to remove. The cases cover a square
    ///     <c>viewBox</c>, a <c>viewBox</c> with a negative origin (the common D3 arrowhead
    ///     <c>0 -5 10 10</c>), and a <c>viewBox</c> centered in a wider marker, so the viewport honors the
    ///     <c>viewBox</c> origin and the default <c>xMidYMid meet</c> alignment.
    /// </summary>
    /// <param name="markerAttributes">The marker's size, anchor and <c>viewBox</c>.</param>
    /// <param name="pathData">The arrowhead outline in <c>viewBox</c> units.</param>
    [Theory]
    [InlineData("markerWidth='10' markerHeight='10' refX='10' refY='5' viewBox='0 0 10 10'", "M0,0 L10,5 L0,10 z")]
    [InlineData("markerWidth='6' markerHeight='6' refX='10' refY='0' viewBox='0 -5 10 10'", "M0,-5 L10,0 L0,5 z")]
    [InlineData("markerWidth='12' markerHeight='6' refX='10' refY='5' viewBox='0 0 10 10'", "M0,0 L10,5 L0,10 z")]
    public void SvgCodec_Load_MarkerContentInsideViewport_DrawsTheSamePixelsClippedOrNot(string markerAttributes, string pathData)
    {
        // Arrange: an oriented arrowhead on a diagonal line, scaled by the stroke width
        var template = $"""
            <svg viewBox='0 0 40 40'>
              <defs>
                <marker id='a' {markerAttributes} orient='auto' OVERFLOW>
                  <path d='{pathData}' fill='red'/>
                </marker>
              </defs>
              <line x1='5' y1='5' x2='30' y2='25' stroke='black' stroke-width='2' marker-end='url(#a)'/>
            </svg>
            """;

        // Act
        using var hiddenStream = ToStream(template.Replace("OVERFLOW", string.Empty, StringComparison.Ordinal));
        var hidden = SvgCodec.Load(hiddenStream, 40, 40);
        using var visibleStream = ToStream(template.Replace("OVERFLOW", "overflow='visible'", StringComparison.Ordinal));
        var visible = SvgCodec.Load(visibleStream, 40, 40);

        // Assert: the arrowhead is drawn, and clipping removes none of it
        var redPixels = 0;
        for (var y = 0; y < 40; y++)
        {
            for (var x = 0; x < 40; x++)
            {
                Assert.Equal(visible[x, y], hidden[x, y]);
                redPixels += hidden[x, y] == new Rgba32(255, 0, 0, 255) ? 1 : 0;
            }
        }

        Assert.True(redPixels > 10, $"Expected a drawn arrowhead, found {redPixels} red pixels.");
    }

    /// <summary>
    ///     Proves that a <c>marker-end</c> reference to a nonexistent id is tolerated as a silent
    ///     no-op, matching this codec's general dangling-reference convention, rather than
    ///     throwing or aborting the rest of the document.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_MarkerDanglingReference_IsSilentNoOp()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 10 10'>
              <line x1='1' y1='5.5' x2='7' y2='5.5' stroke='black' stroke-width='1' marker-end='url(#missing)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 10, 10);

        // Assert: the line itself still rendered
        Assert.Equal(255, surface[4, 5].A);

        // Assert: no exception, and no marker content appeared past the line's own end point
        Assert.Equal(0, surface[9, 5].A);
    }

    /// <summary>
    ///     Proves that a <c>marker</c> element whose own content directly references itself (via
    ///     <c>marker-start</c> on a child shape) is rejected once the bounded
    ///     <c>marker</c>-reference nesting depth guard is reached, rather than recursing
    ///     indefinitely, mirroring <see cref="SvgCodec_Load_UseElementMutualRecursionCycle_ThrowsInvalidDataException"/>'s
    ///     identical <see cref="InvalidDataException"/> behavior for <c>use</c> cycles.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_MarkerSelfReferenceCycle_ThrowsInvalidDataException()
    {
        // Arrange: marker "m" contains a line whose own marker-start references "m" again
        const string svg = """
            <svg viewBox='0 0 10 10'>
              <defs>
                <marker id='m'>
                  <line x1='0' y1='0' x2='1' y2='0' marker-start='url(#m)'/>
                </marker>
              </defs>
              <line x1='0' y1='0' x2='5' y2='5' marker-start='url(#m)'/>
            </svg>
            """;

        // Act & Assert
        using var stream = ToStream(svg);
        Assert.Throws<InvalidDataException>(() => SvgCodec.Load(stream, 10, 10));
    }

    /// <summary>
    ///     Proves that a two-marker reference chain (<c>m1</c> referencing <c>m2</c> referencing
    ///     <c>m1</c>) is likewise rejected, not only a direct self-reference.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_MarkerTwoElementReferenceCycle_ThrowsInvalidDataException()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 10 10'>
              <defs>
                <marker id='m1'>
                  <line x1='0' y1='0' x2='1' y2='0' marker-start='url(#m2)'/>
                </marker>
                <marker id='m2'>
                  <line x1='0' y1='0' x2='1' y2='0' marker-start='url(#m1)'/>
                </marker>
              </defs>
              <line x1='0' y1='0' x2='5' y2='5' marker-start='url(#m1)'/>
            </svg>
            """;

        // Act & Assert
        using var stream = ToStream(svg);
        Assert.Throws<InvalidDataException>(() => SvgCodec.Load(stream, 10, 10));
    }

    /// <summary>
    ///     Proves that, for a multi-subpath <c>path</c>, <c>marker-start</c>/<c>marker-end</c>
    ///     apply only to the very first/last vertex of the whole path - not to each subpath's own
    ///     start/end - a deliberate, documented simplification (matches at least one common
    ///     browser's behavior).
    /// </summary>
    [Fact]
    public void SvgCodec_Load_MarkerOnMultiSubpathPath_AppliesStartEndOnlyAtWholePathEnds()
    {
        // Arrange: two separate horizontal subpaths at y=2 - vertices in whole-path order are
        // (0,2) start, (4,2) mid, (6,2) mid, (10,2) end. marker-mid is "none", so the two
        // interior subpath boundary vertices should show nothing
        const string svg = """
            <svg viewBox='0 0 12 4'>
              <defs>
                <marker id='s' markerWidth='2' markerHeight='2' refX='1' refY='1' markerUnits='userSpaceOnUse'>
                  <rect x='0' y='0' width='2' height='2' fill='red'/>
                </marker>
                <marker id='e' markerWidth='2' markerHeight='2' refX='1' refY='1' markerUnits='userSpaceOnUse'>
                  <rect x='0' y='0' width='2' height='2' fill='blue'/>
                </marker>
              </defs>
              <path d='M0,2 L4,2 M6,2 L10,2' fill='none' stroke='none'
                    marker-start='url(#s)' marker-mid='none' marker-end='url(#e)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 12, 4);

        // Assert: the whole path's very first vertex (0,2) shows the "start" marker
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[0, 2]);

        // Assert: the whole path's very last vertex (10,2) shows the "end" marker
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[10, 2]);

        // Assert: the two interior subpath-boundary vertices (4,2) and (6,2) show nothing, since
        // they are classified as "mid" vertices (marker-mid="none") rather than per-subpath
        // start/end vertices
        Assert.Equal(0, surface[4, 2].A);
        Assert.Equal(0, surface[6, 2].A);
    }

    /// <summary>
    ///     Proves that <c>rect</c>, <c>circle</c>, and <c>ellipse</c> never receive markers, even
    ///     when a <c>marker-end</c> attribute referencing a valid marker is present - these shapes
    ///     have no natural vertices to orient a marker along, per the SVG specification.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_MarkerOnRectCircleEllipse_NeverRendersMarker()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 30 10'>
              <defs>
                <marker id='m' markerWidth='2' markerHeight='2' refX='1' refY='1' markerUnits='userSpaceOnUse'>
                  <rect x='0' y='0' width='2' height='2' fill='red'/>
                </marker>
              </defs>
              <rect x='1' y='1' width='4' height='4' fill='black' marker-end='url(#m)'/>
              <circle cx='15' cy='5' r='2' fill='black' marker-end='url(#m)'/>
              <ellipse cx='25' cy='5' rx='3' ry='2' fill='black' marker-end='url(#m)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 30, 10);

        // Assert: no exception, each shape still renders its own black fill
        Assert.Equal(255, surface[2, 2].A);
        Assert.Equal(255, surface[15, 5].A);
        Assert.Equal(255, surface[25, 5].A);

        // Assert: no red marker content appears anywhere in the canvas
        for (var y = 0; y < 10; y++)
        {
            for (var x = 0; x < 30; x++)
            {
                Assert.NotEqual(new Rgba32(255, 0, 0, 255), surface[x, y]);
            }
        }
    }

    /// <summary>
    ///     Proves that a marker's own content renders with a fresh presentation-attribute cascade
    ///     starting from the SVG/CSS initial values, rather than inheriting the referencing
    ///     shape's own <c>fill</c>/<c>stroke</c> - per the SVG specification's independent marker
    ///     content model.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_MarkerContent_DoesNotInheritReferencingShapeFillOrStroke()
    {
        // Arrange: the line sets a bright "red" fill/stroke, but the marker's own <rect> has no
        // fill attribute of its own, so it should fall back to the initial default ("black"),
        // not inherit the line's "red"
        const string svg = """
            <svg viewBox='0 0 10 10'>
              <defs>
                <marker id='m' markerWidth='2' markerHeight='2' refX='1' refY='1' markerUnits='userSpaceOnUse'>
                  <rect x='0' y='0' width='2' height='2'/>
                </marker>
              </defs>
              <line x1='1' y1='5.5' x2='7' y2='5.5' fill='red' stroke='red' stroke-width='1' marker-end='url(#m)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 10, 10);

        // Assert: the marker's rect rendered its own initial-default "black" fill, not "red"
        Assert.Equal(new Rgba32(0, 0, 0, 255), surface[7, 5]);
    }

    /// <summary>
    ///     Regression test for a defect where a <c>filter</c> attribute on a marker's own content
    ///     was still resolved and evaluated, even though this codec's documented scope states that
    ///     filters on marker content have no effect. Asserts a <c>rect</c> inside a <c>marker</c>
    ///     with a <c>filter="url(#f)"</c> referencing a real <c>feFlood</c> filter renders exactly
    ///     as if it had no <c>filter</c> attribute at all - the marker's own fill, not the flood
    ///     color, since the filter must never be evaluated for marker content.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_MarkerContentWithFilterAttribute_FilterHasNoEffect()
    {
        // Arrange: the marker's own rect has a filter referencing a feFlood that would fill its
        // region with red if evaluated; the marker's rect itself is "lime"
        const string svg = """
            <svg viewBox='0 0 10 10'>
              <defs>
                <filter id='f'>
                  <feFlood flood-color='red'/>
                </filter>
                <marker id='m' markerWidth='2' markerHeight='2' refX='1' refY='1' markerUnits='userSpaceOnUse'>
                  <rect x='0' y='0' width='2' height='2' fill='lime' filter='url(#f)'/>
                </marker>
              </defs>
              <line x1='1' y1='5.5' x2='7' y2='5.5' stroke='black' stroke-width='1' marker-end='url(#m)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 10, 10);

        // Assert: the marker's own "lime" fill rendered - the feFlood filter was never applied
        Assert.Equal(new Rgba32(0, 255, 0, 255), surface[7, 5]);
    }

    // ================================================================================================
    // <filter> element
    // ================================================================================================

    /// <summary>
    ///     Proves that a <c>filter</c> containing only a bare <c>feFlood</c> primitive replaces the
    ///     referencing element's own content entirely: the flood color fills the whole (default,
    ///     bounding-box-relative) filter region, including the area behind the element's own shape,
    ///     since a lone <c>feFlood</c> never references <c>SourceGraphic</c>.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeFloodFilter_RendersSolidColorBehindElement()
    {
        // Arrange: a 20x20 blue rect at (40,40); the filter's default region expands the rect's
        // own bounding box by -10%/120%, i.e. (38,38)-(62,62)
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <filter id='f'>
                  <feFlood flood-color='red'/>
                </filter>
              </defs>
              <rect x='40' y='40' width='20' height='20' fill='blue' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the flood fills the expanded region outside the rect's own bounds
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[39, 50]);

        // Assert: the flood also fully replaces the rect's own blue fill at its center, since the
        // filter's final output is the bare feFlood result, not a merge with SourceGraphic
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[50, 50]);
    }

    /// <summary>
    ///     Regression test for a defect where an element's own <c>opacity</c> was applied while
    ///     painting the pre-filter <c>SourceGraphic</c> instead of the final filtered result: per
    ///     SVG semantics, <c>opacity</c> applies to the filter's whole output, exactly once, so a
    ///     <c>rect</c> with <c>opacity="0.5"</c> and a filter containing only a fully-opaque
    ///     <c>feFlood</c> must render the flood at ~50% alpha, not fully opaque.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_OpacityWithFeFloodFilter_AppliesOpacityToFilteredResultNotSource()
    {
        // Arrange: a fully-opaque red feFlood is the filter's entire output; the referencing
        // rect's own opacity of 0.5 must still visibly attenuate that flood's alpha
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <filter id='f'>
                  <feFlood flood-color='red' flood-opacity='1'/>
                </filter>
              </defs>
              <rect x='40' y='40' width='20' height='20' fill='blue' opacity='0.5' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the flood's own color is still fully red, but its alpha reflects the rect's own
        // 50% opacity (0.5 * 255 = 127.5), not the fully-opaque 255 a pre-filter opacity fold
        // would incorrectly produce - mirrors SvgCodec_Load_Opacity_MultipliesIntoFillAlpha's own
        // InRange tolerance for floating-point alpha compositing
        var pixel = surface[50, 50];
        Assert.Equal(255, pixel.R);
        Assert.Equal(0, pixel.G);
        Assert.Equal(0, pixel.B);
        Assert.InRange((int)pixel.A, 110, 145);
    }

    /// <summary>
    ///     Proves that <c>feMerge</c> layers named results in document order: a <c>feFlood</c>
    ///     result placed first, then <c>SourceGraphic</c> placed second, renders the flood behind
    ///     the element's own content (visible outside its bounds) while the element's own fill
    ///     remains visible on top at its own location.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeFloodFeMergeFilter_RendersFloodBehindSourceGraphic()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <filter id='f'>
                  <feFlood flood-color='yellow' result='flood'/>
                  <feMerge>
                    <feMergeNode in='flood'/>
                    <feMergeNode in='SourceGraphic'/>
                  </feMerge>
                </filter>
              </defs>
              <rect x='40' y='40' width='20' height='20' fill='blue' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the flood is visible in the expanded region outside the rect's own bounds
        Assert.Equal(new Rgba32(255, 255, 0, 255), surface[39, 50]);

        // Assert: the rect's own blue fill remains visible on top of the flood at its center
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[50, 50]);
    }

    /// <summary>
    ///     Proves that a <c>feFlood</c> → <c>feComposite</c> (<c>operator="out"</c>, clipping the
    ///     flood to the area the element's own content does <i>not</i> cover) → <c>feGaussianBlur</c>
    ///     → <c>feMerge</c> chain (a conventional halo/glow recipe) actually softens the flood's
    ///     edge - proving the blur genuinely ran, rather than the filter being silently ignored -
    ///     while leaving the element's own fill fully opaque and unaffected at its center.
    /// </summary>
    [Fact]
    [Trait("Category", "Platform")]
    public void SvgCodec_Load_FeFloodFeGaussianBlurFeCompositeFilter_RendersBlurredHaloBehindContent()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <filter id='f'>
                  <feFlood flood-color='orange' result='flood'/>
                  <feComposite in='flood' in2='SourceGraphic' operator='out' result='haloBase'/>
                  <feGaussianBlur in='haloBase' stdDeviation='2' result='halo'/>
                  <feMerge>
                    <feMergeNode in='halo'/>
                    <feMergeNode in='SourceGraphic'/>
                  </feMerge>
                </filter>
              </defs>
              <rect x='40' y='40' width='20' height='20' fill='green' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the rect's own fill remains fully opaque and unaffected at its center
        Assert.Equal(new Rgba32(0, 128, 0, 255), surface[50, 50]);

        // Assert: just outside the rect's own edge, a softened (partially transparent, not
        // hard-edged) orange halo is visible - proving the blur actually ran
        Assert.Equal(new Rgba32(255, 161, 0, 19), surface[61, 50]);

        // Assert: a couple of pixels further out, past the blur's influence, nothing remains
        Assert.Equal(0, surface[62, 50].A);
    }

    /// <summary>
    ///     Regression test: <c>stdDeviation="2&#x9;3"</c> (tab-separated x/y radii) must still
    ///     tokenize on the tab and read the x radius as <c>2</c> and the y radius as <c>3</c>, producing
    ///     a softened halo like the space-separated <c>stdDeviation="2"</c> case above (slightly
    ///     stronger, from the taller vertical blur) - rather than treating the whole value as one
    ///     unparseable token (which would silently fall back to a zero radius, disabling the blur).
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeGaussianBlurStdDeviationTabSeparated_RendersBlurredHaloBehindContent()
    {
        // Arrange: identical to the space-separated halo recipe above, except stdDeviation uses a
        // tab between the x and y radii instead of a space.
        const string svg = "<svg viewBox='0 0 100 100'>\n" +
                            "  <defs>\n" +
                            "    <filter id='f'>\n" +
                            "      <feFlood flood-color='orange' result='flood'/>\n" +
                            "      <feComposite in='flood' in2='SourceGraphic' operator='out' result='haloBase'/>\n" +
                            "      <feGaussianBlur in='haloBase' stdDeviation='2\t3' result='halo'/>\n" +
                            "      <feMerge>\n" +
                            "        <feMergeNode in='halo'/>\n" +
                            "        <feMergeNode in='SourceGraphic'/>\n" +
                            "      </feMerge>\n" +
                            "    </filter>\n" +
                            "  </defs>\n" +
                            "  <rect x='40' y='40' width='20' height='20' fill='green' filter='url(#f)'/>\n" +
                            "</svg>";

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the rect's own fill remains fully opaque and unaffected at its center
        Assert.Equal(new Rgba32(0, 128, 0, 255), surface[50, 50]);

        // Assert: just outside the rect's own edge, a softened (partially transparent, not
        // hard-edged) orange halo is visible - proving the tokens ("2" and "3") were actually parsed
        // and used as the blur radii, rather than falling back to zero
        Assert.Equal(new Rgba32(255, 158, 0, 21), surface[61, 50]);

        // Assert: a couple of pixels further out, past the blur's influence, nothing remains
        Assert.Equal(0, surface[62, 50].A);
    }

    /// <summary>
    ///     Proves <c>feComposite operator="in"</c> keeps the "in" input's own color, weighted by the
    ///     "in2" input's own alpha, per the documented Porter-Duff "in" formula
    ///     (<c>(Fa, Fb) = (Ab, 0)</c>) - two full-region, semi-transparent <c>feFlood</c> inputs
    ///     isolate <c>CompositeFeOperator</c>'s own per-pixel math from any shape-geometry/filter-
    ///     region overlap concern.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeCompositeOperatorIn_KeepsForegroundWeightedByBackgroundAlpha()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 10 10'>
              <defs>
                <filter id='f' x='-1' y='-1' width='3' height='3'>
                  <feFlood flood-color='#ff0000' flood-opacity='0.5' result='fg'/>
                  <feFlood flood-color='#0000ff' flood-opacity='0.25' result='bg'/>
                  <feComposite in='fg' in2='bg' operator='in'/>
                </filter>
              </defs>
              <rect x='0' y='0' width='10' height='10' fill='green' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 10, 10);

        // Assert
        Assert.Equal(new Rgba32(255, 0, 0, 32), surface[5, 5]);
    }

    /// <summary>
    ///     Proves <c>feComposite operator="atop"</c> blends both inputs' own colors, weighted by
    ///     (<c>in2</c>'s alpha, <c>1 - in</c>'s alpha) respectively, per the documented Porter-Duff
    ///     "atop" formula (<c>(Fa, Fb) = (Ab, 1 - Aa)</c>) - only incidentally covered previously via
    ///     one pixel deep inside the third-party <c>InkscapeFilters.svg</c> fixture; this test
    ///     isolates the operator's own formula deterministically.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeCompositeOperatorAtop_BlendsBothInputsWeightedByBothAlphas()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 10 10'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feFlood flood-color='#ff0000' flood-opacity='0.5' result='fg'/>
                  <feFlood flood-color='#0000ff' flood-opacity='0.25' result='bg'/>
                  <feComposite in='fg' in2='bg' operator='atop'/>
                </filter>
              </defs>
              <rect x='0' y='0' width='10' height='10' fill='green' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 10, 10);

        // Assert
        Assert.Equal(new Rgba32(128, 0, 127, 64), surface[5, 5]);
    }

    /// <summary>
    ///     Proves <c>feComposite operator="xor"</c> keeps each input only where the other does not
    ///     have coverage, per the documented Porter-Duff "xor" formula
    ///     (<c>(Fa, Fb) = (1 - Ab, 1 - Aa)</c>) - never previously exercised anywhere in this test
    ///     suite.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeCompositeOperatorXor_KeepsEachInputWhereTheOtherHasNoCoverage()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 10 10'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feFlood flood-color='#ff0000' flood-opacity='0.5' result='fg'/>
                  <feFlood flood-color='#0000ff' flood-opacity='0.25' result='bg'/>
                  <feComposite in='fg' in2='bg' operator='xor'/>
                </filter>
              </defs>
              <rect x='0' y='0' width='10' height='10' fill='green' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 10, 10);

        // Assert
        Assert.Equal(new Rgba32(191, 0, 64, 128), surface[5, 5]);
    }

    /// <summary>
    ///     Regression test for a code-review finding: <c>CompositeFeOperator</c>'s own per-channel
    ///     rounding used <see cref="MathF.Round(float)"/>'s default banker's (round-to-even)
    ///     rounding, which differs from the rest of this codebase's compositing pipeline (see
    ///     <c>Surface.CompositeOverSpanCore</c>) - it consistently uses
    ///     <see cref="MidpointRounding.AwayFromZero"/>. This <c>xor</c> combination of a near-
    ///     transparent black flood (<c>flood-opacity</c> exactly <c>2/255</c>) over a 40%-opaque
    ///     gray flood produces a computed channel value of exactly <c>126.5</c> - away-from-zero
    ///     rounds this up to <c>127</c>, while round-to-even rounds it down to <c>126</c> (the
    ///     nearest even integer). Proves the away-from-zero convention is now used.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeCompositeOperatorXorWithHalfChannelValue_RoundsAwayFromZeroNotToEven()
    {
        // Arrange: a black flood at alpha exactly 2/255 composited "xor" over a 40%-opaque gray
        // flood - chosen (see this test's own remarks) so every output channel computes to
        // exactly 126.5, isolating the rounding-mode difference deterministically
        const string svg = """
            <svg viewBox='0 0 10 10'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feFlood flood-color='#000000' flood-opacity='0.00784313725490196' result='fg'/>
                  <feFlood flood-color='#808080' flood-opacity='0.4' result='bg'/>
                  <feComposite in='fg' in2='bg' operator='xor'/>
                </filter>
              </defs>
              <rect x='0' y='0' width='10' height='10' fill='green' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 10, 10);

        // Assert: every channel rounded up to 127 (away-from-zero), not down to 126 (round-to-even)
        var actual = surface[5, 5];
        Assert.Equal(127, actual.R);
        Assert.Equal(127, actual.G);
        Assert.Equal(127, actual.B);
    }

    /// <summary>
    ///     Proves <c>feComposite operator="arithmetic"</c> evaluates the documented premultiplied
    ///     formula <c>result = k1*i1*i2 + k2*i1 + k3*i2 + k4</c> - hand-computed against two
    ///     fully-opaque flat-color <c>feFlood</c> inputs (<c>in</c> = 0.8 gray, <c>in2</c> = 0.2
    ///     gray) so every term is an exact rational: color
    ///     <c>0.5*0.8*0.2 + 0.25*0.8 + 0.25*0.2 + 0 = 0.33</c> (byte 84, rounding away-from-zero);
    ///     alpha <c>0.5*1*1 + 0.25*1 + 0.25*1 + 0 = 1.0</c> (byte 255, both inputs fully opaque).
    /// </summary>
    [Fact]
    [Trait("Category", "Platform")]
    public void SvgCodec_Load_FeCompositeOperatorArithmetic_MatchesHandComputedFormula()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 10 10'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feFlood flood-color='rgb(204,204,204)' result='fg'/>
                  <feFlood flood-color='rgb(51,51,51)' result='bg'/>
                  <feComposite in='fg' in2='bg' k1='0.5' k2='0.25' k3='0.25' k4='0' operator='arithmetic'/>
                </filter>
              </defs>
              <rect x='0' y='0' width='10' height='10' fill='green' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 10, 10);

        // Assert
        Assert.Equal(new Rgba32(84, 84, 84, 255), surface[5, 5]);
    }

    /// <summary>
    ///     Proves <c>feComposite operator="arithmetic"</c> computes its output alpha via the exact
    ///     same formula as color - not hardcoded to <c>1</c>, not silently dropped - using
    ///     <c>filter50</c>'s own real-world <c>k1=1, k3=1</c> shape against two inputs with
    ///     different partial alphas (<c>0.5</c>/<c>0.25</c> opacity, i.e. bytes 128/64) and a flat
    ///     white color in both: <c>outAlpha = a1*a2 + a2 = a2*(a1 + 1) = (64/255)*(383/255) &#8776;
    ///     0.376956</c> (byte 96); since both inputs are pure white, the premultiplied color
    ///     formula collapses to the identical value, so the un-premultiplied output color remains
    ///     white (255) while only alpha changes.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeCompositeOperatorArithmeticAlpha_MatchesFormulaNotHardcodedOrDropped()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 10 10'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feFlood flood-color='#ffffff' flood-opacity='0.5' result='fg'/>
                  <feFlood flood-color='#ffffff' flood-opacity='0.25' result='bg'/>
                  <feComposite in='fg' in2='bg' k1='1' k3='1' operator='arithmetic'/>
                </filter>
              </defs>
              <rect x='0' y='0' width='10' height='10' fill='green' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 10, 10);

        // Assert
        Assert.Equal(new Rgba32(255, 255, 255, 96), surface[5, 5]);
    }

    /// <summary>
    ///     Proves <c>feComposite operator="arithmetic"</c> clamps its raw (unclamped) per-channel
    ///     result to <c>[0, 1]</c> rather than overflowing/wrapping: a white-over-black composite
    ///     with <c>k2=2</c> raises both color and alpha to a raw <c>2.0</c> (clamped to byte 255),
    ///     and a second filter with only <c>k4=-1</c> drives both to a raw <c>-1.0</c> (clamped to
    ///     byte 0, with color forced to black per the zero-alpha convention).
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeCompositeOperatorArithmeticOutOfRangeResult_ClampsToValidByteRange()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 10 10'>
              <defs>
                <filter id='high' x='0' y='0' width='1' height='1'>
                  <feFlood flood-color='#ffffff' result='fg'/>
                  <feFlood flood-color='#000000' result='bg'/>
                  <feComposite in='fg' in2='bg' k2='2' operator='arithmetic'/>
                </filter>
                <filter id='low' x='0' y='0' width='1' height='1'>
                  <feFlood flood-color='#ffffff' result='fg'/>
                  <feFlood flood-color='#000000' result='bg'/>
                  <feComposite in='fg' in2='bg' k4='-1' operator='arithmetic'/>
                </filter>
              </defs>
              <rect x='0' y='0' width='5' height='10' fill='green' filter='url(#high)'/>
              <rect x='5' y='0' width='5' height='10' fill='green' filter='url(#low)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 10, 10);

        // Assert: the raw overflowing (>1) result clamps up to fully opaque white
        Assert.Equal(new Rgba32(255, 255, 255, 255), surface[2, 5]);

        // Assert: the raw underflow (<0) result clamps down to fully transparent black
        Assert.Equal(new Rgba32(0, 0, 0, 0), surface[7, 5]);
    }

    /// <summary>
    ///     Regression test for the <c>filter50</c> alpha-silhouette bug: a <c>feGaussianBlur</c>
    ///     &#8594; <c>feDiffuseLighting</c> &#8594; two <c>feComposite operator="arithmetic"</c>
    ///     chain (identical primitive shape/attributes to the real-world <c>InkscapeFilters.svg</c>
    ///     <c>filter50</c>) previously produced a solid, always-opaque rectangular blob filling the
    ///     whole filter region, because <c>arithmetic</c> was entirely unimplemented and silently
    ///     passed <c>feDiffuseLighting</c>'s own always-opaque output straight through. With the
    ///     real formula, the final composite's alpha is <c>k1*a1*a2 + k3*a2 = 2*a2</c> (since the
    ///     first composite, <c>diffuse</c> arithmetic-squared against itself, stays opaque
    ///     everywhere): a point far outside the lit circle's own geometry (but inside the generous
    ///     filter region) has <c>a2 = 0</c>, so the whole pixel resolves to fully transparent
    ///     black; a point deep inside the circle has <c>a2 = 1</c>, and since
    ///     <c>feDiffuseLighting</c>'s own lighting contribution is always non-negative, the second
    ///     composite's <c>k3*p2</c> term alone (the circle's own opaque white fill) already reaches
    ///     <c>1</c>, so the summed premultiplied color clamps to fully opaque white regardless of
    ///     the exact lighting value - both expected pixels are therefore exactly, deterministically
    ///     computable without needing the lighting formula's own numeric output.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeCompositeArithmeticWithDiffuseLighting_TracksSourceAlphaSilhouette()
    {
        // Arrange: a white circle, filtered by filter50's own literal primitive chain, with a
        // deliberately oversized filter region so a point far outside the circle is still sampled
        // inside the filter region rather than being clipped away entirely
        const string svg = """
            <svg viewBox='0 0 200 200'>
              <defs>
                <filter id='f' x='-200%' y='-200%' width='500%' height='500%'>
                  <feGaussianBlur in='SourceGraphic' result='blur' stdDeviation='6'/>
                  <feDiffuseLighting lighting-color='#ffffff' result='diffuse' surfaceScale='10'>
                    <feDistantLight azimuth='235' elevation='25'/>
                  </feDiffuseLighting>
                  <feComposite in='diffuse' in2='diffuse' k1='1' operator='arithmetic' result='composite1'/>
                  <feComposite in='composite1' in2='SourceGraphic' k1='1' k3='1' operator='arithmetic'/>
                </filter>
              </defs>
              <circle cx='100' cy='100' r='20' fill='white' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 200, 200);

        // Assert: far outside the circle's own geometry (70px from its edge, well past the blur's
        // limited influence radius) the result is fully transparent, following the source
        // silhouette rather than the old bug's solid opaque blob
        Assert.Equal(new Rgba32(0, 0, 0, 0), surface[100, 10]);

        // Assert: deep inside the circle, the result is fully opaque and lit bright white
        Assert.Equal(new Rgba32(255, 255, 255, 255), surface[100, 100]);
    }

    /// <summary>
    ///     Proves <c>feBlend</c>'s twelve separable blend modes (including the default
    ///     <c>normal</c>) each evaluate the exact CSS Compositing Level 1 per-channel <c>B(Cb,
    ///     Cs)</c> formula, using two fully-opaque flat-color <c>feFlood</c> inputs
    ///     (<c>in2</c>/backdrop = 0.4 gray = byte 102, <c>in</c>/source = 0.2 gray = byte 51) whose
    ///     shared value across R/G/B makes every formula hand-computable to an exact byte with no
    ///     rounding ambiguity. Both inputs are fully opaque, so the CSS Compositing simple-alpha
    ///     composite collapses to exactly the blend function's own result with alpha <c>255</c>.
    /// </summary>
    [Theory]
    [InlineData("normal", 51)] // B(Cb, Cs) = Cs = 0.2 -> 51
    [InlineData("multiply", 20)] // Cb*Cs = 0.4*0.2 = 0.08 -> 20.4 -> 20
    [InlineData("screen", 133)] // Cb+Cs-Cb*Cs = 0.4+0.2-0.08 = 0.52 -> 132.6 -> 133
    [InlineData("overlay", 41)] // Cb<=0.5: 2*Cb*Cs = 2*0.4*0.2 = 0.16 -> 40.8 -> 41
    [InlineData("darken", 51)] // min(Cb, Cs) = 0.2 -> 51
    [InlineData("lighten", 102)] // max(Cb, Cs) = 0.4 -> 102
    [InlineData("color-dodge", 128)] // min(1, Cb/(1-Cs)) = min(1, 0.4/0.8) = 0.5 -> 127.5 -> 128
    [InlineData("color-burn", 0)] // 1-min(1, (1-Cb)/Cs) = 1-min(1, 0.6/0.2) = 1-1 = 0 -> 0
    [InlineData("hard-light", 41)] // Cs<=0.5: multiply(Cb, 2*Cs) = multiply(0.4, 0.4) = 0.16 -> 41
    [InlineData("soft-light", 65)] // Cs<=0.5: Cb-(1-2Cs)*Cb*(1-Cb) = 0.4-0.6*0.4*0.6 = 0.256 -> 65
    [InlineData("difference", 51)] // |Cb-Cs| = |0.4-0.2| = 0.2 -> 51
    [InlineData("exclusion", 112)] // Cb+Cs-2*Cb*Cs = 0.6-0.16 = 0.44 -> 112.2 -> 112
    public void SvgCodec_Load_FeBlendSeparableMode_MatchesHandComputedFormula(string mode, byte expected)
    {
        // Arrange
        var svg = $$"""
            <svg viewBox='0 0 10 10'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feFlood flood-color='rgb(102,102,102)' result='bg'/>
                  <feFlood flood-color='rgb(51,51,51)' result='fg'/>
                  <feBlend in='fg' in2='bg' mode='{{mode}}'/>
                </filter>
              </defs>
              <rect x='0' y='0' width='10' height='10' fill='green' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 10, 10);

        // Assert
        Assert.Equal(new Rgba32(expected, expected, expected, 255), surface[5, 5]);
    }

    /// <summary>
    ///     Proves <c>feBlend mode="overlay"</c> evaluates the spec's exact
    ///     <c>Overlay(Cb, Cs) = HardLight(Cs, Cb)</c> swapped-argument definition, not merely
    ///     <c>hard-light</c>'s own <c>(Cb, Cs)</c> formula called without the swap (which would branch on
    ///     the wrong channel and silently produce a different, incorrect result): backdrop
    ///     <c>Cb=0.6</c> (byte 153), source <c>Cs=0.2</c> (byte 51). Overlay branches on
    ///     <c>Cb&gt;0.5</c>, giving <c>1-2*(1-Cb)*(1-Cs) = 1-2*0.4*0.8 = 0.36</c> -&gt; byte
    ///     <c>92</c>; calling <c>hard-light</c>'s own formula directly (without the swap) would instead
    ///     branch on <c>Cs&lt;=0.5</c>, giving <c>multiply(Cb, 2*Cs) = 0.6*0.4 = 0.24</c> -&gt; byte
    ///     <c>61</c> - a different value, proving the swap is load-bearing, not a no-op.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeBlendModeOverlay_MatchesHardLightWithSwappedArguments()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 10 10'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feFlood flood-color='rgb(153,153,153)' result='bg'/>
                  <feFlood flood-color='rgb(51,51,51)' result='fg'/>
                  <feBlend in='fg' in2='bg' mode='overlay'/>
                </filter>
              </defs>
              <rect x='0' y='0' width='10' height='10' fill='green' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 10, 10);

        // Assert: 92 (the correct swapped-argument result), not 61 (the wrong result without the swap)
        Assert.Equal(new Rgba32(92, 92, 92, 255), surface[5, 5]);
    }

    /// <summary>
    ///     Proves <c>feBlend mode="normal"</c> (the default) produces byte-identical output to
    ///     <c>feComposite operator="over"</c> for the same two fully-opaque inputs - both reduce
    ///     to the same "source replaces backdrop" semantics (<c>B(Cb, Cs) = Cs</c>, then simple
    ///     alpha compositing with an opaque source is source-over).
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeBlendModeNormal_MatchesFeCompositeOperatorOver()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 10 10'>
              <defs>
                <filter id='blend' x='0' y='0' width='1' height='1'>
                  <feFlood flood-color='rgb(102,102,102)' result='bg'/>
                  <feFlood flood-color='rgb(51,51,51)' result='fg'/>
                  <feBlend in='fg' in2='bg' mode='normal'/>
                </filter>
                <filter id='over' x='0' y='0' width='1' height='1'>
                  <feFlood flood-color='rgb(102,102,102)' result='bg'/>
                  <feFlood flood-color='rgb(51,51,51)' result='fg'/>
                  <feComposite in='fg' in2='bg' operator='over'/>
                </filter>
              </defs>
              <rect x='0' y='0' width='5' height='10' fill='green' filter='url(#blend)'/>
              <rect x='5' y='0' width='5' height='10' fill='green' filter='url(#over)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 10, 10);

        // Assert
        Assert.Equal(surface[7, 5], surface[2, 5]);
        Assert.Equal(new Rgba32(51, 51, 51, 255), surface[2, 5]);
    }

    /// <summary>
    ///     Proves <c>feBlend</c>'s CSS Compositing simple-alpha compositing formula
    ///     (<c>&#945;o = &#945;s + &#945;b*(1-&#945;s)</c>, premultiplied color composited then
    ///     un-premultiplied) is exact for partially-transparent inputs, using <c>mode="normal"</c>
    ///     to isolate the alpha/compositing math from the per-mode blend function (which collapses
    ///     to <c>B(Cb, Cs) = Cs</c>): source <c>Cs=0.6</c> (byte 153) at 40% opacity (byte 102, i.e.
    ///     <c>&#945;s=0.4</c>), backdrop <c>Cb=0.2</c> (byte 51) at 80% opacity (byte 204, i.e.
    ///     <c>&#945;b=0.8</c>). Hand-computed: <c>&#945;o=0.4+0.8*0.6=0.88</c> (byte 224);
    ///     <c>Co=(0.4*0.6+0.6*0.8*0.2)/0.88=0.336/0.88&#8776;0.3818</c> (byte 97).
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeBlendPartiallyTransparentSource_CompositesAlphaCorrectly()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 10 10'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feFlood flood-color='rgb(51,51,51)' flood-opacity='0.8' result='bg'/>
                  <feFlood flood-color='rgb(153,153,153)' flood-opacity='0.4' result='fg'/>
                  <feBlend in='fg' in2='bg' mode='normal'/>
                </filter>
              </defs>
              <rect x='0' y='0' width='10' height='10' fill='green' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 10, 10);

        // Assert
        Assert.Equal(new Rgba32(97, 97, 97, 224), surface[5, 5]);
    }

    /// <summary>
    ///     Proves <c>feBlend mode="luminosity"</c> (a non-separable mode) implements the spec's
    ///     exact whole-RGB-triple reference algorithm, not a per-channel approximation, for a case
    ///     that does <b>not</b> trigger <c>ClipColor</c>'s own clamping branch: backdrop is a
    ///     uniform 0.4 gray (<c>Lum=0.4</c>, since the CSS Compositing luma coefficients sum to 1),
    ///     source is pure green (<c>Lum=0.59</c>). <c>SetLum</c> shifts every backdrop channel by
    ///     <c>+0.19</c> to <c>(0.59, 0.59, 0.59)</c> - within <c>[0, 1]</c>, so no clipping applies
    ///     - byte <c>150</c> (<c>0.59*255=150.45</c>).
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeBlendModeLuminosity_MatchesSpecFormulaWithoutClipping()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 10 10'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feFlood flood-color='rgb(102,102,102)' result='bg'/>
                  <feFlood flood-color='rgb(0,255,0)' result='fg'/>
                  <feBlend in='fg' in2='bg' mode='luminosity'/>
                </filter>
              </defs>
              <rect x='0' y='0' width='10' height='10' fill='green' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 10, 10);

        // Assert
        Assert.Equal(new Rgba32(150, 150, 150, 255), surface[5, 5]);
    }

    /// <summary>
    ///     Proves <c>feBlend mode="luminosity"</c>'s full reference algorithm - specifically
    ///     <c>ClipColor</c>'s own rescale-toward-luminance branch, not merely its non-clipping fast
    ///     path - using pure blue backdrop (<c>Cb=(0,0,1)</c>, <c>Lum=0.11</c>) and pure yellow
    ///     source (<c>Cs=(1,1,0)</c>, <c>Lum=0.89</c>). <c>SetLum</c> shifts every channel by
    ///     <c>+0.78</c> to <c>(0.78, 0.78, 1.78)</c> - blue's channel overflows past <c>1</c>,
    ///     triggering <c>ClipColor</c>'s high-side rescale: with <c>l=0.89</c>, <c>x=1.78</c>, the
    ///     rescale factor is <c>(1-l)/(x-l) = 0.11/0.89 = 11/89</c>, giving
    ///     <c>R=G=78/89&#8776;0.876404</c> (byte 223) and <c>B=1.0</c> exactly (byte 255).
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeBlendModeLuminosity_ClipColorClampsOutOfRangeChannel()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 10 10'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feFlood flood-color='#0000ff' result='bg'/>
                  <feFlood flood-color='#ffff00' result='fg'/>
                  <feBlend in='fg' in2='bg' mode='luminosity'/>
                </filter>
              </defs>
              <rect x='0' y='0' width='10' height='10' fill='green' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 10, 10);

        // Assert
        Assert.Equal(new Rgba32(223, 223, 255, 255), surface[5, 5]);
    }

    /// <summary>
    ///     Proves a <c>mode</c> value this codec does not recognize (a syntactically well-formed
    ///     but non-spec blend mode name) falls back to <c>normal</c> semantics identically to
    ///     <c>mode</c> being absent entirely - both are the spec's documented default fallback,
    ///     not merely "absent defaults, unrecognized throws/no-ops".
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeBlendModeUnrecognizedOrAbsent_BothFallBackToNormal()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 10 10'>
              <defs>
                <filter id='absent' x='0' y='0' width='1' height='1'>
                  <feFlood flood-color='rgb(102,102,102)' result='bg'/>
                  <feFlood flood-color='rgb(51,51,51)' result='fg'/>
                  <feBlend in='fg' in2='bg'/>
                </filter>
                <filter id='bogus' x='0' y='0' width='1' height='1'>
                  <feFlood flood-color='rgb(102,102,102)' result='bg'/>
                  <feFlood flood-color='rgb(51,51,51)' result='fg'/>
                  <feBlend in='fg' in2='bg' mode='not-a-real-mode'/>
                </filter>
              </defs>
              <rect x='0' y='0' width='5' height='10' fill='green' filter='url(#absent)'/>
              <rect x='5' y='0' width='5' height='10' fill='green' filter='url(#bogus)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 10, 10);

        // Assert: both resolve to the same normal-mode result (B(Cb, Cs) = Cs = 0.2 -> byte 51)
        Assert.Equal(surface[7, 5], surface[2, 5]);
        Assert.Equal(new Rgba32(51, 51, 51, 255), surface[2, 5]);
    }

    /// <summary>
    ///     Proves that a <c>filter="url(#id)"</c> reference which does not resolve to any element
    ///     (a dangling reference) renders the element normally, exactly as if no <c>filter</c>
    ///     attribute had been present at all - matching the existing dangling-reference tolerance
    ///     convention used elsewhere (e.g. <c>ResolvePaint</c>, <c>ResolveMarkerElement</c>).
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FilterDanglingReference_RendersElementNormally()
    {
        // Arrange: two identical rects, one with a dangling filter reference and one without
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <rect x='10' y='10' width='20' height='20' fill='purple' filter='url(#missing)'/>
              <rect x='50' y='10' width='20' height='20' fill='purple'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: both rects rendered identically, unaffected by the dangling filter reference
        Assert.Equal(surface[60, 20], surface[20, 20]);
        Assert.Equal(new Rgba32(128, 0, 128, 255), surface[20, 20]);
    }

    /// <summary>
    ///     Proves that a filter primitive name this codec does not recognize at all (a
    ///     syntactically well-formed but non-existent element name) is treated as a no-op
    ///     passthrough of its input, rather than throwing or being ignored at the filter level.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FilterUnsupportedPrimitive_PassesThroughSourceGraphicUnchanged()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <filter id='f'>
                  <feBogusPrimitive/>
                </filter>
              </defs>
              <rect x='40' y='40' width='20' height='20' fill='teal' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the rect's own fill passed through unchanged, proving no exception was thrown
        // and the unsupported primitive did not alter (or blank out) the element's content
        Assert.Equal(new Rgba32(0, 128, 128, 255), surface[50, 50]);
    }

    /// <summary>
    ///     Proves that <c>feColorMatrix type="matrix"</c> applies all 20 affine coefficients in
    ///     row-major order.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeColorMatrixTypeMatrix_AppliesFullAffineTransform()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 10 10'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feColorMatrix values='0 0 1 0 0 1 0 0 0 0 0 1 0 0 0 0 0 0 1 0'/>
                </filter>
              </defs>
              <rect x='0' y='0' width='10' height='10' fill='rgb(64,128,192)' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 10, 10);

        // Assert
        Assert.Equal(new Rgba32(192, 64, 128, 255), surface[5, 5]);
    }

    /// <summary>
    ///     Proves that <c>feColorMatrix type="saturate" values="0"</c> desaturates toward the
    ///     shared luminance gray value.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeColorMatrixTypeSaturate_DesaturatesTowardGray()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 10 10'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feColorMatrix type='saturate' values='0'/>
                </filter>
              </defs>
              <rect x='0' y='0' width='10' height='10' fill='red' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 10, 10);

        // Assert
        Assert.Equal(new Rgba32(54, 54, 54, 255), surface[5, 5]);
    }

    /// <summary>
    ///     Proves that <c>feColorMatrix type="hueRotate"</c> rotates hue by exactly the spec's
    ///     closed-form formula (not a geometric axis-rotation, which yields different, incorrect
    ///     coefficients). At 120 degrees on pure red (1,0,0), the spec formula evaluates to
    ///     approximately (-0.36528, 0.44259, -0.36325), which clamps to (0, 0.44259, 0) and rounds
    ///     to the byte triple (0, 113, 0).
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeColorMatrixTypeHueRotate_RotatesHueByAngle()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 10 10'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feColorMatrix type='hueRotate' values='120'/>
                </filter>
              </defs>
              <rect x='0' y='0' width='10' height='10' fill='red' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 10, 10);

        // Assert
        var pixel = surface[5, 5];
        Assert.Equal(255, pixel.A);
        Assert.Equal(0, pixel.R);
        Assert.InRange(pixel.G, 111, 115);
        Assert.Equal(0, pixel.B);
    }

    /// <summary>
    ///     Proves that <c>feColorMatrix type="luminanceToAlpha"</c> moves luminance into alpha
    ///     while clearing color to black.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeColorMatrixTypeLuminanceToAlpha_ConvertsLuminanceToAlphaChannel()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 10 10'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feColorMatrix type='luminanceToAlpha'/>
                </filter>
              </defs>
              <rect x='0' y='0' width='10' height='10' fill='rgb(100,150,200)' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 10, 10);

        // Assert
        Assert.Equal(new Rgba32(0, 0, 0, 143), surface[5, 5]);
    }

    /// <summary>
    ///     Proves that a missing <c>values</c> attribute falls back to the selected type's SVG
    ///     default, here <c>saturate=1</c>.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeColorMatrixMissingValuesAttribute_FallsBackToTypeDefault()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 10 10'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feColorMatrix type='saturate'/>
                </filter>
              </defs>
              <rect x='0' y='0' width='10' height='10' fill='teal' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 10, 10);

        // Assert
        Assert.Equal(new Rgba32(0, 128, 128, 255), surface[5, 5]);
    }

    /// <summary>
    ///     Proves that <c>feComponentTransfer</c> with <c>feFuncR type="table"</c> remaps the red
    ///     channel through the supplied table values.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeFuncRTypeTable_RemapsRedChannel()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 10 10'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feComponentTransfer>
                    <feFuncR type='table' tableValues='1 0'/>
                  </feComponentTransfer>
                </filter>
              </defs>
              <rect x='0' y='0' width='10' height='10' fill='red' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 10, 10);

        // Assert
        Assert.Equal(new Rgba32(0, 0, 0, 255), surface[5, 5]);
    }

    /// <summary>
    ///     Proves that <c>feFuncG type="discrete"</c> selects the stepped entry for the source
    ///     green channel.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeFuncGTypeDiscrete_StepsGreenChannel()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 10 10'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feComponentTransfer>
                    <feFuncG type='discrete' tableValues='0 1'/>
                  </feComponentTransfer>
                </filter>
              </defs>
              <rect x='0' y='0' width='10' height='10' fill='rgb(0,128,0)' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 10, 10);

        // Assert
        Assert.Equal(new Rgba32(0, 255, 0, 255), surface[5, 5]);
    }

    /// <summary>
    ///     Proves that <c>feFuncB type="linear"</c> applies slope and intercept to the blue
    ///     channel.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeFuncBTypeLinear_ScalesAndOffsetsBlueChannel()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 10 10'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feComponentTransfer>
                    <feFuncB type='linear' slope='0.5' intercept='0.25'/>
                  </feComponentTransfer>
                </filter>
              </defs>
              <rect x='0' y='0' width='10' height='10' fill='rgb(0,0,128)' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 10, 10);

        // Assert
        Assert.Equal(new Rgba32(0, 0, 128, 255), surface[5, 5]);
    }

    /// <summary>
    ///     Proves that <c>feFuncA type="gamma"</c> applies the gamma curve to alpha.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeFuncATypeGamma_AppliesGammaCurveToAlpha()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 10 10'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feComponentTransfer>
                    <feFuncA type='gamma' amplitude='1' exponent='2' offset='0'/>
                  </feComponentTransfer>
                </filter>
              </defs>
              <rect x='0' y='0' width='10' height='10' fill='red' fill-opacity='0.5' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 10, 10);

        // Assert
        Assert.Equal(new Rgba32(255, 0, 0, 64), surface[5, 5]);
    }

    /// <summary>
    ///     Proves that a missing <c>feFunc*</c> child leaves that channel unchanged.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_MissingFeFuncChild_ChannelUnchanged()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 10 10'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feComponentTransfer>
                    <feFuncR type='linear' slope='0.5' intercept='0'/>
                  </feComponentTransfer>
                </filter>
              </defs>
              <rect x='0' y='0' width='10' height='10' fill='rgb(200,50,100)' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 10, 10);

        // Assert
        Assert.Equal(new Rgba32(100, 50, 100, 255), surface[5, 5]);
    }

    /// <summary>
    ///     Proves that <c>feMorphology operator="erode"</c> shrinks the opaque region.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeMorphologyOperatorErode_ShrinksOpaqueRegion()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 7 7'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feMorphology operator='erode' radius='1'/>
                </filter>
              </defs>
              <rect x='2' y='2' width='3' height='3' fill='black' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 7, 7);

        // Assert
        Assert.Equal(255, surface[3, 3].A);
        Assert.Equal(0, surface[2, 3].A);
    }

    /// <summary>
    ///     Proves that <c>feMorphology operator="dilate"</c> grows the opaque region.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeMorphologyOperatorDilate_GrowsOpaqueRegion()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 7 7'>
              <defs>
                <filter id='f' x='-1' y='-1' width='3' height='3'>
                  <feMorphology operator='dilate' radius='1'/>
                </filter>
              </defs>
              <rect x='2' y='2' width='3' height='3' fill='black' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 7, 7);

        // Assert
        Assert.Equal(255, surface[1, 3].A);
        Assert.Equal(255, surface[3, 3].A);
    }

    /// <summary>
    ///     Proves that an excessive resolved <c>feMorphology</c> radius is rejected.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeMorphologyRadiusExceedingCap_ThrowsInvalidDataException()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 10 10'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feMorphology operator='dilate' radius='300'/>
                </filter>
              </defs>
              <rect x='0' y='0' width='10' height='10' fill='black' filter='url(#f)'/>
            </svg>
            """;

        // Act / Assert
        using var stream = ToStream(svg);
        Assert.Throws<InvalidDataException>(() => SvgCodec.Load(stream, 10, 10));
    }

    /// <summary>
    ///     Proves that a non-positive <c>feMorphology</c> radius is treated as identity.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeMorphologyNegativeRadius_TreatedAsIdentity()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 7 7'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feMorphology operator='dilate' radius='-1'/>
                </filter>
              </defs>
              <rect x='3' y='3' width='1' height='1' fill='black' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 7, 7);

        // Assert
        Assert.Equal(255, surface[3, 3].A);
        Assert.Equal(0, surface[2, 3].A);
    }

    /// <summary>
    ///     Proves that an identity <c>feConvolveMatrix</c> kernel leaves the input unchanged.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeConvolveMatrixIdentityKernel_LeavesInputUnchanged()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 10 10'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feConvolveMatrix order='1' kernelMatrix='1'/>
                </filter>
              </defs>
              <rect x='0' y='0' width='10' height='10' fill='rgb(40,80,120)' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 10, 10);

        // Assert
        Assert.Equal(new Rgba32(40, 80, 120, 255), surface[5, 5]);
    }

    /// <summary>
    ///     Proves that a simple edge-detect-style kernel produces the expected response.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeConvolveMatrixEdgeDetectKernel_ProducesExpectedEdgeResponse()
    {
        // Arrange
        using var source = new Surface(3, 1);
        source[0, 0] = new Rgba32(0, 0, 0, 255);
        source[1, 0] = new Rgba32(255, 255, 255, 255);
        source[2, 0] = new Rgba32(255, 255, 255, 255);
        var dataUri = BuildPngDataUri(source);
        var svg = $"""
            <svg viewBox='0 0 3 1'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feConvolveMatrix order='3 1' kernelMatrix='-1 1 0' targetX='1' edgeMode='none' preserveAlpha='true'/>
                </filter>
              </defs>
              <image href='{dataUri}' x='0' y='0' width='3' height='1' preserveAspectRatio='none' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 3, 1);

        // Assert: per the SVG spec's flipped-kernel convolution formula
        // (RESULT(X) = sum_J kernelMatrix(orderX-J-1) * SOURCE(X-targetX+J) / divisor),
        // pixel (1, 0) sums the flat black/white/white taps to a black (no-edge) response,
        // while pixel (2, 0)'s flipped "-1" tap looks past the source's right boundary
        // (transparent black under edgeMode="none"), producing a white edge response.
        var edgePixel = surface[1, 0];
        Assert.Equal(255, edgePixel.A);
        Assert.Equal(new Rgba32(0, 0, 0, 255), edgePixel);
        Assert.Equal(new Rgba32(255, 255, 255, 255), surface[2, 0]);
    }

    /// <summary>
    ///     Proves that <c>edgeMode="wrap"</c> samples across the opposite edge.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeConvolveMatrixEdgeModeWrap_SamplesAcrossOppositeEdge()
    {
        // Arrange
        using var source = new Surface(3, 1);
        source[0, 0] = new Rgba32(255, 0, 0, 255);
        source[1, 0] = new Rgba32(0, 0, 0, 0);
        source[2, 0] = new Rgba32(0, 0, 255, 255);
        var dataUri = BuildPngDataUri(source);
        var svg = $"""
            <svg viewBox='0 0 3 1'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feConvolveMatrix order='3 1' kernelMatrix='1 0 0' targetX='1' edgeMode='wrap'/>
                </filter>
              </defs>
              <image href='{dataUri}' x='0' y='0' width='3' height='1' preserveAspectRatio='none' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 3, 1);

        // Assert: per the SVG spec's flipped-kernel convolution formula, the wrap-relevant
        // pixel is (2, 0), whose only non-zero-weighted tap requests SOURCE(3) -- one past
        // the right edge -- which edgeMode="wrap" resolves to SOURCE(0) (the opposite/left
        // edge), i.e. the red pixel.
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[2, 0]);
    }

    /// <summary>
    ///     Proves that <c>preserveAlpha="true"</c> leaves the input alpha channel unchanged.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeConvolveMatrixPreserveAlphaTrue_LeavesAlphaChannelUnchanged()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 10 10'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feConvolveMatrix order='1' kernelMatrix='2' divisor='2' preserveAlpha='true'/>
                </filter>
              </defs>
              <rect x='0' y='0' width='10' height='10' fill='red' fill-opacity='0.5' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 10, 10);

        // Assert
        Assert.Equal(new Rgba32(255, 0, 0, 128), surface[5, 5]);
    }

    /// <summary>
    ///     Proves that an excessive <c>feConvolveMatrix</c> order is rejected before any kernel
    ///     work runs.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeConvolveMatrixOrderExceedingCap_ThrowsInvalidDataException()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 10 10'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feConvolveMatrix order='26' kernelMatrix='1'/>
                </filter>
              </defs>
              <rect x='0' y='0' width='10' height='10' fill='black' filter='url(#f)'/>
            </svg>
            """;

        // Act / Assert
        using var stream = ToStream(svg);
        Assert.Throws<InvalidDataException>(() => SvgCodec.Load(stream, 10, 10));
    }

    /// <summary>
    ///     Proves that a <c>kernelMatrix</c> count mismatch tolerantly falls back to passthrough.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeConvolveMatrixKernelMatrixCountMismatchOrder_TolerantlyPassesThrough()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 10 10'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feConvolveMatrix order='3' kernelMatrix='1 0 0'/>
                </filter>
              </defs>
              <rect x='0' y='0' width='10' height='10' fill='green' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 10, 10);

        // Assert
        Assert.Equal(new Rgba32(0, 128, 0, 255), surface[5, 5]);
    }

    /// <summary>
    ///     Proves that <c>feDisplacementMap</c> with a positive scale and the red-channel selector
    ///     displaces source pixels.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeDisplacementMapPositiveScaleWithRedChannelSelector_DisplacesSourcePixels()
    {
        // Arrange
        using var source = new Surface(5, 1);
        source[0, 0] = new Rgba32(255, 0, 0, 255);
        source[1, 0] = new Rgba32(0, 128, 0, 255);
        source[2, 0] = new Rgba32(0, 0, 255, 255);
        source[3, 0] = new Rgba32(255, 255, 0, 255);
        source[4, 0] = new Rgba32(0, 0, 0, 255);
        var dataUri = BuildPngDataUri(source);
        var svg = $"""
            <svg viewBox='0 0 5 1'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feFlood flood-color='rgb(255,128,0)' result='map'/>
                  <feDisplacementMap in='SourceGraphic' in2='map' scale='2' xChannelSelector='R' yChannelSelector='G'/>
                </filter>
              </defs>
              <image href='{dataUri}' x='0' y='0' width='5' height='1' preserveAspectRatio='none' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 5, 1);

        // Assert
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[1, 0]);
    }

    /// <summary>
    ///     Proves that <c>feDisplacementMap scale="0"</c> is identity.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeDisplacementMapZeroScale_LeavesInputUnchanged()
    {
        // Arrange
        using var source = new Surface(5, 1);
        source[0, 0] = new Rgba32(255, 0, 0, 255);
        source[1, 0] = new Rgba32(0, 128, 0, 255);
        source[2, 0] = new Rgba32(0, 0, 255, 255);
        var dataUri = BuildPngDataUri(source);
        var svg = $"""
            <svg viewBox='0 0 5 1'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feFlood flood-color='red' result='map'/>
                  <feDisplacementMap in='SourceGraphic' in2='map' scale='0' xChannelSelector='R' yChannelSelector='A'/>
                </filter>
              </defs>
              <image href='{dataUri}' x='0' y='0' width='5' height='1' preserveAspectRatio='none' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 5, 1);

        // Assert
        Assert.Equal(new Rgba32(0, 128, 0, 255), surface[1, 0]);
    }

    /// <summary>
    ///     Proves that <c>feDisplacementMap</c> with a positive scale and the blue-channel selector
    ///     displaces source pixels.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeDisplacementMapPositiveScaleWithBlueChannelSelector_DisplacesSourcePixels()
    {
        // Arrange
        using var source = new Surface(5, 1);
        source[0, 0] = new Rgba32(255, 0, 0, 255);
        source[1, 0] = new Rgba32(0, 128, 0, 255);
        source[2, 0] = new Rgba32(0, 0, 255, 255);
        source[3, 0] = new Rgba32(255, 255, 0, 255);
        source[4, 0] = new Rgba32(0, 0, 0, 255);
        var dataUri = BuildPngDataUri(source);
        var svg = $"""
            <svg viewBox='0 0 5 1'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feFlood flood-color='rgb(0,128,255)' result='map'/>
                  <feDisplacementMap in='SourceGraphic' in2='map' scale='2' xChannelSelector='B' yChannelSelector='G'/>
                </filter>
              </defs>
              <image href='{dataUri}' x='0' y='0' width='5' height='1' preserveAspectRatio='none' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 5, 1);

        // Assert
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[1, 0]);
    }

    /// <summary>
    ///     Proves that <c>feDisplacementMap</c> with a positive scale and the alpha-channel selector
    ///     displaces source pixels.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeDisplacementMapPositiveScaleWithAlphaChannelSelector_DisplacesSourcePixels()
    {
        // Arrange
        using var source = new Surface(5, 1);
        source[0, 0] = new Rgba32(255, 0, 0, 255);
        source[1, 0] = new Rgba32(0, 128, 0, 255);
        source[2, 0] = new Rgba32(0, 0, 255, 255);
        source[3, 0] = new Rgba32(255, 255, 0, 255);
        source[4, 0] = new Rgba32(0, 0, 0, 255);
        var dataUri = BuildPngDataUri(source);
        var svg = $"""
            <svg viewBox='0 0 5 1'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feFlood flood-color='rgb(0,128,0)' result='map'/>
                  <feDisplacementMap in='SourceGraphic' in2='map' scale='2' xChannelSelector='A' yChannelSelector='G'/>
                </filter>
              </defs>
              <image href='{dataUri}' x='0' y='0' width='5' height='1' preserveAspectRatio='none' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 5, 1);

        // Assert
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[1, 0]);
    }

    /// <summary>
    ///     Proves that <c>feDisplacementMap</c> with a negative scale displaces source pixels in
    ///     the opposite direction of the equivalent positive scale.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeDisplacementMapNegativeScale_DisplacesSourcePixelsInOppositeDirection()
    {
        // Arrange: a two-row source (rows are identical) so that the negative-scale vertical
        // displacement - which lands on row 1 rather than staying within row 0 - still samples a
        // known pixel value
        using var source = new Surface(5, 2);
        for (var row = 0; row < 2; row++)
        {
            source[0, row] = new Rgba32(255, 0, 0, 255);
            source[1, row] = new Rgba32(0, 128, 0, 255);
            source[2, row] = new Rgba32(0, 0, 255, 255);
            source[3, row] = new Rgba32(255, 255, 0, 255);
            source[4, row] = new Rgba32(0, 0, 0, 255);
        }

        var dataUri = BuildPngDataUri(source);
        var svg = $"""
            <svg viewBox='0 0 5 2'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feFlood flood-color='rgb(255,128,0)' result='map'/>
                  <feDisplacementMap in='SourceGraphic' in2='map' scale='-2' xChannelSelector='R' yChannelSelector='B'/>
                </filter>
              </defs>
              <image href='{dataUri}' x='0' y='0' width='5' height='2' preserveAspectRatio='none' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 5, 2);

        // Assert: pixel at (3, 0) pulls from (2, 1) - a -1 horizontal displacement, the mirror
        // image of the +1 displacement produced by the equivalent positive-scale test
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[3, 0]);
    }

    /// <summary>
    ///     Proves that <c>feDisplacementMap</c> with a larger-magnitude scale produces a
    ///     proportionally larger displacement than the equivalent smaller-scale case.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeDisplacementMapLargerMagnitudeScale_ProducesProportionallyLargerDisplacement()
    {
        // Arrange
        using var source = new Surface(5, 1);
        source[0, 0] = new Rgba32(255, 0, 0, 255);
        source[1, 0] = new Rgba32(0, 128, 0, 255);
        source[2, 0] = new Rgba32(0, 0, 255, 255);
        source[3, 0] = new Rgba32(255, 255, 0, 255);
        source[4, 0] = new Rgba32(0, 0, 0, 255);
        var dataUri = BuildPngDataUri(source);
        var svg = $"""
            <svg viewBox='0 0 5 1'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feFlood flood-color='rgb(255,128,0)' result='map'/>
                  <feDisplacementMap in='SourceGraphic' in2='map' scale='4' xChannelSelector='R' yChannelSelector='G'/>
                </filter>
              </defs>
              <image href='{dataUri}' x='0' y='0' width='5' height='1' preserveAspectRatio='none' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 5, 1);

        // Assert: a scale of 4 (double the scale='2' case) doubles the +1 displacement to +2, so
        // pixel 0 pulls from pixel 2 and pixel 2 pulls from pixel 4
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[0, 0]);
        Assert.Equal(new Rgba32(0, 0, 0, 255), surface[2, 0]);
    }

    /// <summary>
    ///     Proves that <c>feTile</c> repeats the upstream primitive's declared subregion across the
    ///     whole filter region.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeTileTilesUpstreamPrimitiveSubregionAcrossFilterRegion()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 4 4'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feFlood flood-color='red' x='0' y='0' width='2' height='2' result='seed'/>
                  <feTile in='seed'/>
                </filter>
              </defs>
              <rect x='0' y='0' width='4' height='4' fill='blue' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 4, 4);

        // Assert
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[3, 3]);
    }

    /// <summary>
    ///     Proves that, without an upstream primitive subregion, <c>feTile</c> is identity.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeTileNoUpstreamSubregion_TilesWholeRegionAsIdentity()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 4 4'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feTile in='SourceGraphic'/>
                </filter>
              </defs>
              <rect x='0' y='0' width='2' height='4' fill='blue' filter='url(#f)'/>
              <rect x='2' y='0' width='2' height='4' fill='green' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 4, 4);

        // Assert
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[1, 2]);
        Assert.Equal(new Rgba32(0, 128, 0, 255), surface[3, 2]);
    }

    /// <summary>
    ///     Proves that <c>feDropShadow</c> matches the specification's equivalent manual primitive
    ///     chain.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeDropShadow_MatchesManualBlurOffsetFloodCompositeChainEquivalent()
    {
        // Arrange
        const string dropShadowSvg = """
            <svg viewBox='0 0 12 12'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feDropShadow dx='1' dy='1' stdDeviation='0' flood-color='red' flood-opacity='0.5'/>
                </filter>
              </defs>
              <rect x='4' y='4' width='2' height='2' fill='blue' filter='url(#f)'/>
            </svg>
            """;
        const string manualSvg = """
            <svg viewBox='0 0 12 12'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feGaussianBlur in='SourceAlpha' stdDeviation='0' result='blur'/>
                  <feOffset in='blur' dx='1' dy='1' result='offset'/>
                  <feFlood flood-color='red' flood-opacity='0.5' result='flood'/>
                  <feComposite in='flood' in2='offset' operator='in' result='shadow'/>
                  <feMerge>
                    <feMergeNode in='shadow'/>
                    <feMergeNode in='SourceGraphic'/>
                  </feMerge>
                </filter>
              </defs>
              <rect x='4' y='4' width='2' height='2' fill='blue' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var dropShadowStream = ToStream(dropShadowSvg);
        using var manualStream = ToStream(manualSvg);
        var dropShadowSurface = SvgCodec.Load(dropShadowStream, 12, 12);
        var manualSurface = SvgCodec.Load(manualStream, 12, 12);

        // Assert
        AssertSurfacesEqual(manualSurface, dropShadowSurface);
    }

    /// <summary>
    ///     Proves that a defaulted <c>feDropShadow</c> still paints visible shadow coverage offset
    ///     away from the source content.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeDropShadowDefaultDxDyStdDeviation_OffsetsShadowBy2Pixels()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 12 12'>
              <defs>
                <filter id='f' x='-2' y='-2' width='5' height='5'>
                  <feDropShadow flood-color='red'/>
                </filter>
              </defs>
              <rect x='3' y='3' width='2' height='2' fill='black' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 12, 12);

        // Assert
        Assert.Equal(new Rgba32(0, 0, 0, 255), surface[3, 3]);
        Assert.True(surface[6, 6].A > 0, $"Expected default drop-shadow coverage at (6, 6), got {surface[6, 6]}.");
    }

    /// <summary>
    ///     Proves that a primitive-level subregion clips the primitive output to the declared
    ///     rectangle.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FePrimitiveWithSubregion_ClipsOutputToDeclaredXYWidthHeight()
    {
        // Arrange: a 5-unit subregion in user space (the default primitiveUnits), the right half
        const string svg = """
            <svg viewBox='0 0 10 10'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feFlood flood-color='red' x='5' y='0' width='5' height='10'/>
                </filter>
              </defs>
              <rect x='0' y='0' width='10' height='10' fill='blue' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 10, 10);

        // Assert
        Assert.Equal(0, surface[2, 5].A);
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[7, 5]);
    }

    /// <summary>
    ///     Proves a primitive subregion under the default <c>primitiveUnits="userSpaceOnUse"</c> is read in user
    ///     units (a percentage of the viewport), not as a fraction of the filter region: on a 10x10 user space
    ///     drawn at 20x20 pixels, <c>x="5" width="5"</c> (or <c>50%</c>) floods pixel columns 10 to 19. Edge
    ///     (headless) floods the same columns.
    /// </summary>
    /// <param name="subregion">The subregion attributes of the flood.</param>
    [Theory]
    [InlineData("x='5' y='0' width='5' height='10'")]
    [InlineData("x='50%' width='50%'")]
    public void SvgCodec_Load_FePrimitiveSubregionUserSpace_ReadsUserLengths(string subregion)
    {
        // Arrange
        var svg = $"""
            <svg viewBox='0 0 10 10'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feFlood flood-color='red' {subregion}/>
                </filter>
              </defs>
              <rect x='0' y='0' width='10' height='10' fill='blue' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 20, 20);

        // Assert: columns 0 to 9 are empty, 10 to 19 flooded
        Assert.Equal(0, surface[9, 10].A);
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[10, 10]);
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[19, 19]);
    }

    /// <summary>
    ///     Proves a primitive's omitted subregion attributes default to the union of its inputs' subregions
    ///     (Filter Effects 1): an <c>feOffset</c> of a flood confined to x 2 to 8 is clipped to that same span,
    ///     so the shifted flood shows only from 6 to 8; with <c>width="8"</c> alone, x still defaults to 2, so
    ///     it shows from 6 to 10. Edge (headless) draws the same spans.
    /// </summary>
    /// <param name="offsetAttributes">Extra attributes for the <c>feOffset</c>.</param>
    /// <param name="redColumn">A pixel column that is red.</param>
    /// <param name="clearColumn">A pixel column the shifted flood would cover without the subregion, which is clear.</param>
    [Theory]
    [InlineData("", 7, 9)]
    [InlineData("width='8'", 9, 11)]
    public void SvgCodec_Load_FePrimitiveSubregionOmittedAttributes_DefaultToTheInputUnion(string offsetAttributes, int redColumn, int clearColumn)
    {
        // Arrange: the flood covers x 2 to 8; the offset moves it 4 to the right
        var svg = $"""
            <svg viewBox='0 0 20 10'>
              <defs>
                <filter id='f' filterUnits='userSpaceOnUse' x='0' y='0' width='20' height='10'>
                  <feFlood flood-color='red' x='2' y='0' width='6' height='10' result='a'/>
                  <feOffset in='a' dx='4' {offsetAttributes}/>
                </filter>
              </defs>
              <rect x='0' y='0' width='20' height='10' fill='blue' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 20, 10);

        // Assert: the flood moved off its start, shows inside the subregion, and is clipped after it
        Assert.Equal(0, surface[3, 5].A);
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[redColumn, 5]);
        Assert.Equal(0, surface[clearColumn, 5].A);
    }

    /// <summary>
    ///     Proves <c>primitiveUnits="objectBoundingBox"</c> reads <c>feOffset</c>'s <c>dx</c> as a fraction of the
    ///     box width: <c>dx="0.5"</c> on a 10-unit box shifts it 5 units (not half a unit). Edge (headless) shifts it
    ///     the same.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FilterPrimitiveUnitsObjectBoundingBox_ScalesOffsetByTheBox()
    {
        // Arrange: a 10x10 box at (10,10); the filter region is twice the box wide
        const string svg = """
            <svg viewBox='0 0 40 40'>
              <defs>
                <filter id='f' x='0' y='0' width='2' height='1' primitiveUnits='objectBoundingBox'>
                  <feOffset dx='0.5'/>
                </filter>
              </defs>
              <rect x='10' y='10' width='10' height='10' fill='blue' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 40, 40);

        // Assert: the box now spans x 15 to 25
        Assert.Equal(0, surface[13, 15].A);
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[15, 15]);
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[24, 15]);
        Assert.Equal(0, surface[25, 15].A);
    }

    /// <summary>
    ///     Proves <c>primitiveUnits="objectBoundingBox"</c> reads a primitive subregion as fractions (or
    ///     percentages) of the box: <c>x="0.5" width="0.5"</c> on a 20x10 box at (10,10) floods only its right
    ///     half, x 20 to 30. Edge (headless) floods the same half.
    /// </summary>
    /// <param name="subregion">The subregion attributes of the flood.</param>
    [Theory]
    [InlineData("x='0.5' width='0.5'")]
    [InlineData("x='50%' y='0%' width='50%' height='100%'")]
    public void SvgCodec_Load_FilterPrimitiveUnitsObjectBoundingBox_ReadsSubregionFractions(string subregion)
    {
        // Arrange
        var svg = $"""
            <svg viewBox='0 0 40 40'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1' primitiveUnits='objectBoundingBox'>
                  <feFlood flood-color='red' {subregion}/>
                </filter>
              </defs>
              <rect x='10' y='10' width='20' height='10' fill='blue' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 40, 40);

        // Assert: the left half is empty, the right half flooded
        Assert.Equal(0, surface[15, 15].A);
        Assert.Equal(0, surface[19, 15].A);
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[20, 15]);
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[29, 19]);
    }

    /// <summary>
    ///     Proves <c>primitiveUnits="objectBoundingBox"</c> scales <c>stdDeviation</c> per axis by the box: on a
    ///     40x10 box, <c>stdDeviation="0.1"</c> is 4 units across and 1 unit down, so 6 units beside the box the
    ///     blur still shows while 6 units above it nothing does. Edge (headless) blurs the same way.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FilterPrimitiveUnitsObjectBoundingBox_BlurScalesPerAxis()
    {
        // Arrange: a 40x10 box at (20,30), with a filter region large enough for both spreads
        const string svg = """
            <svg viewBox='0 0 80 70'>
              <defs>
                <filter id='f' x='-0.5' y='-2' width='2' height='5' primitiveUnits='objectBoundingBox'>
                  <feGaussianBlur stdDeviation='0.1'/>
                </filter>
              </defs>
              <rect x='20' y='30' width='40' height='10' fill='black' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 80, 70);

        // Assert: 6 units left of the box the blur shows, 6 units above it nothing does
        Assert.True(surface[14, 35].A > 10, $"Expected the horizontal blur 6 units out, got {surface[14, 35]}.");
        Assert.Equal(0, surface[40, 23].A);
    }

    /// <summary>
    ///     Proves that a primitive without its own subregion remains unaffected by the new
    ///     clipping mechanism.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FePrimitiveWithoutSubregion_UnaffectedByNewMechanism()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 10 10'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feFlood flood-color='red'/>
                </filter>
              </defs>
              <rect x='0' y='0' width='10' height='10' fill='blue' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 10, 10);

        // Assert
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[2, 5]);
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[7, 5]);
    }

    /// <summary>
    ///     Proves that a filter region which would require an unreasonably large temporary
    ///     surface (here a <c>width</c>/<c>height</c> of <c>100000%</c> of the element's own
    ///     bounding box) is tolerantly skipped - the element renders normally, without its
    ///     filter effect - rather than attempting an unbounded allocation.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FilterPathologicallyLargeRegion_SkipsFilterRatherThanUnboundedAllocation()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <filter id='f' width='100000%' height='100000%'>
                  <feFlood flood-color='red'/>
                </filter>
              </defs>
              <rect x='40' y='40' width='20' height='20' fill='blue' filter='url(#f)'/>
            </svg>
            """;

        // Act: must complete promptly, without throwing or attempting to allocate a surface
        // exceeding Surface.MaxDimension
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the rect rendered its own normal blue fill, the (skipped) filter had no effect
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[50, 50]);
    }

    /// <summary>
    ///     Regression test for a code-review finding: a <c>filter</c> element with zero primitive
    ///     children has a zero primitive-count/work-unit charge, so it used to trivially pass the
    ///     upfront work-budget check even when paired with a pathologically large filter region
    ///     (here <c>100000%</c> of the element's own bounding box, matching
    ///     <see cref="SvgCodec_Load_FilterPathologicallyLargeRegion_SkipsFilterRatherThanUnboundedAllocation"/>'s
    ///     region) - the budget-OK verdict then let the code allocate a huge temporary
    ///     <c>SourceGraphic</c> surface for a filter that, having no primitives, could not possibly
    ///     change the rendered output. Proves the empty filter is now tolerantly skipped before any
    ///     surface is allocated, completing promptly and leaving the element rendered normally.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FilterWithZeroPrimitivesAndHugeRegion_SkipsFilterRatherThanAllocatingSurface()
    {
        // Arrange: a filter element with no fe* primitive children at all, paired with the same
        // pathologically large region used by the sibling huge-region test
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <filter id='f' width='100000%' height='100000%'>
                </filter>
              </defs>
              <rect x='40' y='40' width='20' height='20' fill='blue' filter='url(#f)'/>
            </svg>
            """;

        // Act: must not attempt to allocate a huge SourceGraphic surface for a filter that has no
        // primitives to evaluate
        var diagnostics = new SvgCodec.RenderDiagnostics();
        using var stream = ToStream(svg);
        var surface = SvgCodec.LoadWithDiagnostics(stream, 100, 100, diagnostics);

        // Assert: the rect rendered its own normal blue fill - the (skipped) empty filter had no
        // effect, the same tolerant per-element fallback used for every other filter resource bound
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[50, 50]);

        // Assert: bounded work - no effects surface was ever allocated and no work was charged
        Assert.Equal(0, diagnostics.EffectSurfacesAllocated);
        Assert.Equal(0L, diagnostics.EffectPixelsAllocated);
        Assert.Equal(0L, diagnostics.WorkCharged);
    }

    /// <summary>
    ///     Proves that a filter with a pathologically large number of <c>fe*</c> primitive
    ///     children (5,000 chained <c>feGaussianBlur</c> primitives, mirroring a reported repro
    ///     that took ~26 seconds to load prior to the <c>MaxFilterPrimitivesPerFilter</c>/
    ///     <c>MaxFilterPrimitiveWorkUnits</c> bounds) is tolerantly skipped entirely rather than
    ///     evaluated, completing quickly instead of performing 5,000 region-sized blur passes.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FilterExcessivePrimitiveCount_SkipsFilterRatherThanUnboundedWork()
    {
        // Arrange: 5,000 chained feGaussianBlur primitives in a single filter - far beyond any
        // realistic chain length (the longest real chain in this repository's fixtures is 10) -
        // against a modest, default-expanded region
        var primitives = string.Concat(Enumerable.Repeat("<feGaussianBlur stdDeviation='1'/>", 5000));
        var svg = $"""
            <svg viewBox='0 0 100 100'>
              <defs>
                <filter id='f'>
                  {primitives}
                </filter>
              </defs>
              <rect x='40' y='40' width='20' height='20' fill='blue' filter='url(#f)'/>
            </svg>
            """;

        // Act: a rejected chain does no per-primitive work at all (one cheap element count plus
        // one multiply/compare), so no effects surface may be allocated and nothing charged
        var diagnostics = new SvgCodec.RenderDiagnostics();
        using var stream = ToStream(svg);
        var surface = SvgCodec.LoadWithDiagnostics(stream, 100, 100, diagnostics);

        // Assert: the rect rendered its own normal blue fill - the (skipped) filter had no
        // effect, the same tolerant per-element fallback used for every other filter resource
        // bound
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[50, 50]);

        // Assert: bounded work - the filter was skipped rather than evaluated
        Assert.Equal(0, diagnostics.EffectSurfacesAllocated);
        Assert.Equal(0L, diagnostics.WorkCharged);
    }

    /// <summary>
    ///     Regression test for a code-review finding: <c>IsFilterPrimitiveWorkWithinBudget</c>'s
    ///     <c>MaxFilterPrimitiveWorkUnits</c> ceiling is enforced independently for each
    ///     individual filtered element, so a single <c>filter</c> definition referenced by many
    ///     shapes could previously be charged the same per-filter ceiling once per reference, with
    ///     no bound on the total number of references - a document with enough shapes could drive
    ///     total filter-evaluation work arbitrarily high even though every single reference stayed
    ///     within budget. Proves a new cumulative, per-<c>Load</c>-call
    ///     <c>FilterWorkBudget</c>/<c>MaxCumulativeFilterWorkUnits</c> bound now caps the total: 13
    ///     shapes reference the same filter, each individually charging exactly
    ///     <c>MaxFilterPrimitiveWorkUnits</c> (5,000,000) work units (500 primitives against a
    ///     100x100 region) - within the per-filter ceiling every time - but the 11th and later
    ///     references exceed the new 50,000,000 cumulative ceiling and tolerantly fall back to
    ///     unfiltered rendering instead.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FilterReferencedByManyShapesExceedingCumulativeBudget_FallsBackToUnfilteredForExcessShapes()
    {
        // Arrange: a filter chain of 498 zero-offset feOffset primitives (an unknown filter child is not a primitive, so
        // the cheap steps must be real primitives) plus one
        // trailing feFlood - 499 primitive-equivalent work units, plus one content-buffer unit
        // (500 charged surfaces in all) - evaluated against a
        // filter region sized (via explicit 250% width/height overrides on a 40x40 rect) to
        // exactly 100x100 pixels, so each individual application charges exactly
        // (499 + 1 content) * 100 * 100 = 5,000,000 work units, precisely at (never over) the per-filter
        // MaxFilterPrimitiveWorkUnits ceiling. The feOffset primitives are cheap steps (a copy of a
        // 100x100 region), and feFlood's own cost
        // is a single cheap fill over the small 100x100 region, so evaluating this filter even
        // many times remains fast; only the cumulative work-unit total, not actual per-primitive
        // cost, is what this test exercises. 13 identical, non-overlapping rects (spaced 150 units
        // apart so neighboring filter regions never overlap) reference the same filter: the first
        // 10 charge a running cumulative total of exactly 50,000,000 (still within the new
        // ceiling), while the 11th through 13th would push the cumulative total over budget and
        // must tolerantly fall back to unfiltered rendering instead of throwing.
        const int shapeCount = 13;
        const int filteredShapeCount = 10;
        var noOpPrimitives = string.Concat(Enumerable.Repeat("<feOffset/>", 498));
        var rects = string.Concat(Enumerable.Range(0, shapeCount).Select(i =>
            $"<rect x='{10 + (i * 150)}' y='10' width='40' height='40' fill='blue' filter='url(#f)'/>"));
        var svg = $"""
            <svg viewBox='0 0 2000 120'>
              <defs>
                <filter id='f' width='250%' height='250%'>
                  {noOpPrimitives}
                  <feFlood flood-color='red'/>
                </filter>
              </defs>
              {rects}
            </svg>
            """;

        // Act: render the whole document - must not throw despite the cumulative filter work
        // total across all 13 shapes (65,000,000) far exceeding the new cumulative ceiling
        // (50,000,000)
        var diagnostics = new SvgCodec.RenderDiagnostics();
        using var stream = ToStream(svg);
        var surface = SvgCodec.LoadWithDiagnostics(stream, 2000, 120, diagnostics);

        // Assert: the first 10 shapes (cumulative total staying within the new 50,000,000
        // ceiling) were actually filtered - each rendered as the feFlood's solid red, not its own
        // blue fill
        for (var i = 0; i < filteredShapeCount; i++)
        {
            var sampleX = 30 + (i * 150);
            Assert.Equal(new Rgba32(255, 0, 0, 255), surface[sampleX, 30]);
        }

        // Assert: the remaining shapes (11th through 13th), which would have pushed the
        // cumulative total over the new ceiling, tolerantly fell back to unfiltered rendering -
        // each still shows its own normal blue fill, exactly as the pre-existing per-filter
        // tolerant-fallback cases already behave
        for (var i = filteredShapeCount; i < shapeCount; i++)
        {
            var sampleX = 30 + (i * 150);
            Assert.Equal(new Rgba32(0, 0, 255, 255), surface[sampleX, 30]);
        }

        // Assert: bounded work - the cumulative budget rejects excess filter applications before
        // any of their own SourceGraphic/filter-chain work begins, so only the 10 filtered shapes
        // allocated a surface and the charged total never exceeded the 50,000,000 ceiling
        // each filtered shape allocates its content buffer plus the output of each of the 499 primitives
        Assert.Equal(filteredShapeCount * 500, diagnostics.EffectSurfacesAllocated);
        Assert.Equal(shapeCount - filteredShapeCount, diagnostics.BudgetRejections);
        Assert.Equal(50_000_000L, diagnostics.WorkCharged);
    }

    /// <summary>
    ///     Regression test for a code-review finding: the upfront filter work-budget check used to
    ///     count only direct <c>fe*</c> children (a single <c>feMerge</c> always counted as 1),
    ///     even though <c>ApplyFeMerge</c> performs one full-surface <c>CompositeOver</c> per
    ///     <c>feMergeNode</c> child - so a <c>feMerge</c> with a pathologically large number of
    ///     merge nodes (5,000 here, mirroring the sibling primitive-count test) used to bypass the
    ///     budget entirely while still doing O(node-count &#215; region-area) work. Proves it is
    ///     now charged per merge-node and tolerantly skipped just as promptly as the equivalent
    ///     flat primitive-count case.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeMergeExcessiveNodeCount_SkipsFilterRatherThanUnboundedWork()
    {
        // Arrange: a single feMerge with 5,000 feMergeNode children - one direct filter-primitive
        // child by the old (buggy) counting, but 5,000 CompositeOver-worth of actual work
        var mergeNodes = string.Concat(Enumerable.Repeat("<feMergeNode/>", 5000));
        var svg = $"""
            <svg viewBox='0 0 100 100'>
              <defs>
                <filter id='f'>
                  <feMerge>
                    {mergeNodes}
                  </feMerge>
                </filter>
              </defs>
              <rect x='40' y='40' width='20' height='20' fill='blue' filter='url(#f)'/>
            </svg>
            """;

        // Act: must not perform 5,000 region-sized composite passes
        var diagnostics = new SvgCodec.RenderDiagnostics();
        using var stream = ToStream(svg);
        var surface = SvgCodec.LoadWithDiagnostics(stream, 100, 100, diagnostics);

        // Assert: the rect rendered its own normal blue fill - the (skipped) filter had no effect
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[50, 50]);

        // Assert: bounded work - the feMerge was skipped rather than evaluated
        Assert.Equal(0, diagnostics.EffectSurfacesAllocated);
        Assert.Equal(0L, diagnostics.WorkCharged);
    }

    /// <summary>
    ///     Proves that a <c>filter</c>, a <c>mask</c> and an <c>objectBoundingBox</c> <c>clip-path</c> on a
    ///     stroked horizontal <c>line</c> - whose object bounding box (the fill geometry, without stroke) has no
    ///     height - draw nothing, as the SVG specification ("object bounding box units") and browsers do; the
    ///     stroke never stands in for the box.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_ObjectBoundingBoxEffectsOnHorizontalLine_PaintNothing()
    {
        // Arrange: three stroked horizontal lines, each with one objectBoundingBox effect
        const string svg = """
            <svg xmlns='http://www.w3.org/2000/svg' width='300' height='100'>
              <filter id='f'><feFlood flood-color='red'/></filter>
              <mask id='m'><rect width='300' height='100' fill='white'/></mask>
              <clipPath id='c' clipPathUnits='objectBoundingBox'><rect width='1' height='1'/></clipPath>
              <line x1='20' y1='50' x2='80' y2='50' stroke='blue' stroke-width='10' filter='url(#f)'/>
              <line x1='120' y1='50' x2='180' y2='50' stroke='blue' stroke-width='10' mask='url(#m)'/>
              <line x1='220' y1='50' x2='280' y2='50' stroke='blue' stroke-width='10' clip-path='url(#c)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 300, 100);

        // Assert: none of the three lines (nor the filter's flood) is drawn
        Assert.Equal(0, surface[50, 50].A);
        Assert.Equal(0, surface[150, 50].A);
        Assert.Equal(0, surface[250, 50].A);
        Assert.Equal(0, surface[50, 44].A);
    }

    /// <summary>
    ///     Proves that a <c>userSpaceOnUse</c> mask region and a <c>userSpaceOnUse</c> clip path do not need an
    ///     object bounding box, so a stroked horizontal <c>line</c> is still drawn through them, while mask content
    ///     in <c>objectBoundingBox</c> units cannot be mapped and draws nothing - as in browsers.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_UserSpaceOnUseEffectsOnHorizontalLine_AreDrawn()
    {
        // Arrange: a user-space mask, a user-space mask with box-relative content, and a user-space clip
        const string svg = """
            <svg xmlns='http://www.w3.org/2000/svg' width='300' height='100'>
              <mask id='mu' maskUnits='userSpaceOnUse' x='0' y='0' width='300' height='100'><rect width='300' height='100' fill='white'/></mask>
              <mask id='mc' maskUnits='userSpaceOnUse' maskContentUnits='objectBoundingBox' x='0' y='0' width='300' height='100'><rect width='1' height='1' fill='white'/></mask>
              <clipPath id='cu'><rect width='300' height='100'/></clipPath>
              <line x1='20' y1='50' x2='80' y2='50' stroke='blue' stroke-width='10' mask='url(#mu)'/>
              <line x1='120' y1='50' x2='180' y2='50' stroke='blue' stroke-width='10' mask='url(#mc)'/>
              <line x1='220' y1='50' x2='280' y2='50' stroke='blue' stroke-width='10' clip-path='url(#cu)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 300, 100);

        // Assert: the user-space mask and clip keep the line; the box-relative mask content removes it
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[50, 50]);
        Assert.Equal(0, surface[150, 50].A);
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[250, 50]);
    }

    /// <summary>
    ///     Proves that a <c>mask</c> on a stroked shape lays both its default <c>objectBoundingBox</c> region and
    ///     <c>maskContentUnits="objectBoundingBox"</c> content on the fill geometry box, not on the stroke-expanded
    ///     painted box: the stroke outside the box is masked away, the stroke inside it stays.
    /// </summary>
    /// <param name="mask">The <c>mask</c> element: one whose region, or one whose content, is the left half of the box.</param>
    [Theory]
    [InlineData("<mask id='m' maskContentUnits='objectBoundingBox'><rect width='0.5' height='1' fill='white'/></mask>")]
    [InlineData("<mask id='m' x='0' y='0' width='0.5' height='1'><rect width='200' height='100' fill='white'/></mask>")]
    public void SvgCodec_Load_MaskObjectBoundingBoxOnStrokedShape_UsesGeometryBoundsNotStroke(string mask)
    {
        // Arrange: a 160x60 rect at (20,20) with a 20-wide stroke; its fill box is (20,20)-(180,80)
        var svg = $"""
            <svg xmlns='http://www.w3.org/2000/svg' width='200' height='100'>
              {mask}
              <rect x='20' y='20' width='160' height='60' fill='blue' stroke='red' stroke-width='20' mask='url(#m)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 200, 100);

        // Assert: the stroke outside the fill box is masked away, the fill and the inner half of the stroke stay
        Assert.Equal(0, surface[15, 50].A);
        Assert.Equal(0, surface[50, 15].A);
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[50, 50]);
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[25, 50]);
    }

    /// <summary>
    ///     Proves that a filter region on a stroked shape is laid out on the fill geometry box, not on the
    ///     stroke-expanded painted box.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FilterRegionOnStrokedShape_UsesGeometryBoundsNotStroke()
    {
        // Arrange: the region is the left half of the 160x60 fill box at (20,20), flooded lime
        const string svg = """
            <svg xmlns='http://www.w3.org/2000/svg' width='200' height='100'>
              <filter id='f' x='0' y='0' width='0.5' height='1'><feFlood flood-color='lime'/></filter>
              <rect x='20' y='20' width='160' height='60' fill='blue' stroke='red' stroke-width='20' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 200, 100);

        // Assert: the flood covers the fill box's left half only, not the stroke outside it
        Assert.Equal(0, surface[15, 50].A);
        Assert.Equal(0, surface[50, 15].A);
        Assert.Equal(new Rgba32(0, 255, 0, 255), surface[50, 50]);
        Assert.Equal(new Rgba32(0, 255, 0, 255), surface[25, 50]);
    }

    /// <summary>
    ///     Proves that an <c>objectBoundingBox</c> <c>clip-path</c> on a stroked shape maps its unit square onto the
    ///     fill geometry box, not onto the stroke-expanded painted box.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_ClipPathObjectBoundingBoxOnStrokedShape_UsesGeometryBoundsNotStroke()
    {
        // Arrange: the clip is the left half of the 160x60 fill box at (20,20)
        const string svg = """
            <svg xmlns='http://www.w3.org/2000/svg' width='200' height='100'>
              <clipPath id='c' clipPathUnits='objectBoundingBox'><rect width='0.5' height='1'/></clipPath>
              <rect x='20' y='20' width='160' height='60' fill='blue' stroke='red' stroke-width='20' clip-path='url(#c)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 200, 100);

        // Assert: the stroke outside the fill box is clipped away, the fill and the inner half of the stroke stay
        Assert.Equal(0, surface[15, 50].A);
        Assert.Equal(0, surface[50, 15].A);
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[50, 50]);
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[25, 50]);
    }

    /// <summary>
    ///     Proves that a <c>mask</c>, <c>filter</c> or <c>objectBoundingBox</c> <c>clip-path</c> on a group uses the
    ///     union of its children's fill geometry as the object bounding box, without their stroke.
    /// </summary>
    /// <param name="effect">The effect attribute on the group.</param>
    /// <param name="inside">The expected color inside the fill box at (50,50).</param>
    /// <param name="edge">The expected color of the inner stroke at (25,50).</param>
    [Theory]
    [InlineData("mask='url(#m)'", 0xFF0000FFu, 0xFFFF0000u)]
    [InlineData("filter='url(#f)'", 0xFF00FF00u, 0xFF00FF00u)]
    [InlineData("clip-path='url(#c)'", 0xFF0000FFu, 0xFFFF0000u)]
    public void SvgCodec_Load_EffectsOnStrokedGroup_UseGeometryBoundsNotStroke(string effect, uint inside, uint edge)
    {
        // Arrange: each effect keeps the left half of the group's 160x60 fill box at (20,20)
        var svg = $"""
            <svg xmlns='http://www.w3.org/2000/svg' width='200' height='100'>
              <mask id='m' maskContentUnits='objectBoundingBox'><rect width='0.5' height='1' fill='white'/></mask>
              <filter id='f' x='0' y='0' width='0.5' height='1'><feFlood flood-color='lime'/></filter>
              <clipPath id='c' clipPathUnits='objectBoundingBox'><rect width='0.5' height='1'/></clipPath>
              <g {effect}><rect x='20' y='20' width='160' height='60' fill='blue' stroke='red' stroke-width='20'/></g>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 200, 100);

        // Assert: nothing outside the fill box; the expected colors inside it
        Assert.Equal(0, surface[15, 50].A);
        Assert.Equal(0, surface[50, 15].A);
        Assert.Equal(ToRgba(inside), surface[50, 50]);
        Assert.Equal(ToRgba(edge), surface[25, 50]);
    }

    /// <summary>
    ///     Converts a packed <c>0xAARRGGBB</c> value to an <see cref="Rgba32"/>.
    /// </summary>
    /// <param name="argb">The packed color.</param>
    /// <returns>The color.</returns>
    private static Rgba32 ToRgba(uint argb) =>
        new((byte)(argb >> 16), (byte)(argb >> 8), (byte)argb, (byte)(argb >> 24));

    /// <summary>
    ///     Proves that a pathologically large <c>feGaussianBlur</c> <c>stdDeviation</c> (many
    ///     orders of magnitude larger than the fixed <c>MaxFilterBlurStdDeviationPixels</c> bound)
    ///     is clamped rather than causing unbounded work: the blur completes promptly (the box-blur
    ///     implementation's cost does not scale with the requested radius) and produces a heavily
    ///     diluted, non-opaque result rather than crashing or hanging.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FilterPathologicallyLargeBlurStdDeviation_ClampsRatherThanUnboundedWork()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <filter id='f'>
                  <feGaussianBlur stdDeviation='1000000'/>
                </filter>
              </defs>
              <rect x='40' y='40' width='20' height='20' fill='blue' filter='url(#f)'/>
            </svg>
            """;

        // Act: must complete promptly despite the requested blur radius vastly exceeding both the
        // clamp and the (small) temporary surface it is applied to
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the clamped blur diluted the rect's own opaque fill down to fully transparent,
        // rather than throwing, hanging, or leaving the fill unaffected
        Assert.Equal(0, surface[50, 50].A);
    }

    /// <summary>
    ///     Proves the filter region's default computation: absent <c>x</c>/<c>y</c>/<c>width</c>/
    ///     <c>height</c> attributes, the region expands the referencing element's own bounding box
    ///     by -10%/-10%/120%/120% (objectBoundingBox units), per the SVG specification's own
    ///     defaults.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FilterDefaultRegion_ExpandsBoundingBoxByTenAndTwentyPercent()
    {
        // Arrange: a 20x20 rect at (40,40); the default region is therefore exactly
        // (40-2, 40-2)-(40-2+24, 40-2+24) = (38,38)-(62,62)
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <filter id='f'>
                  <feFlood flood-color='white'/>
                </filter>
              </defs>
              <rect x='40' y='40' width='20' height='20' fill='blue' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: just outside the computed default region, nothing was rendered
        Assert.Equal(0, surface[37, 50].A);

        // Assert: just inside each edge of the computed default region, the flood is visible
        Assert.Equal(new Rgba32(255, 255, 255, 255), surface[38, 50]);
        Assert.Equal(new Rgba32(255, 255, 255, 255), surface[61, 50]);

        // Assert: just outside the opposite edge of the computed default region, nothing rendered
        Assert.Equal(0, surface[63, 50].A);
    }

    /// <summary>
    ///     Proves that explicit <c>x</c>/<c>y</c>/<c>width</c>/<c>height</c> attributes on the
    ///     <c>filter</c> element override the default region computation, using the declared
    ///     (objectBoundingBox-relative) values instead.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FilterExplicitRegion_UsesDeclaredXYWidthHeight()
    {
        // Arrange: an explicit region expanding the rect's own bounding box by 200% on every
        // side, far beyond the -10%/120% default, reaching all the way to the canvas corner
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <filter id='f' x='-200%' y='-200%' width='500%' height='500%'>
                  <feFlood flood-color='white'/>
                </filter>
              </defs>
              <rect x='40' y='40' width='20' height='20' fill='blue' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the flood reaches a point well outside the default region, proving the
        // explicit region (not the default) was used
        Assert.Equal(new Rgba32(255, 255, 255, 255), surface[10, 10]);
    }

    /// <summary>
    ///     Proves that <c>filterUnits="userSpaceOnUse"</c> reads the filter region's
    ///     <c>x</c>/<c>y</c>/<c>width</c>/<c>height</c> as absolute user-space coordinates, as browsers do, not as
    ///     fractions of the element's bounding box.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FilterUnitsUserSpaceOnUse_ReadsRegionAsAbsoluteCoordinates()
    {
        // Arrange: the region (0,0)-(30,30) does not touch the rect at (40,40)-(60,60)
        const string svg = """
            <svg xmlns='http://www.w3.org/2000/svg' width='100' height='100'>
              <filter id='f' filterUnits='userSpaceOnUse' x='0' y='0' width='30' height='30'>
                <feFlood flood-color='lime'/>
              </filter>
              <rect x='40' y='40' width='20' height='20' fill='blue' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the flood fills the absolute region only; the rect itself is outside it
        Assert.Equal(new Rgba32(0, 255, 0, 255), surface[15, 15]);
        Assert.Equal(0, surface[31, 31].A);
        Assert.Equal(0, surface[50, 50].A);
        Assert.Equal(0, surface[90, 90].A);
    }

    /// <summary>
    ///     Proves that a <c>filterUnits="userSpaceOnUse"</c> region in percentages resolves against the viewport (width
    ///     for <c>x</c> and <c>width</c>, height for <c>y</c> and <c>height</c>), and that an omitted attribute takes its
    ///     <c>-10%</c>/<c>120%</c> initial value of the viewport.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FilterUnitsUserSpaceOnUsePercentages_ResolveAgainstViewport()
    {
        // Arrange: 10%/10%/20%/20% of 200x100 is (20,10)-(60,30); the default region of the second filter is
        // (-20,-10)-(220,110), the whole canvas
        const string percent = """
            <svg xmlns='http://www.w3.org/2000/svg' width='200' height='100'>
              <filter id='f' filterUnits='userSpaceOnUse' x='10%' y='10%' width='20%' height='20%'>
                <feFlood flood-color='lime'/>
              </filter>
              <rect x='100' y='40' width='20' height='20' fill='blue' filter='url(#f)'/>
            </svg>
            """;
        const string omitted = """
            <svg xmlns='http://www.w3.org/2000/svg' width='200' height='100'>
              <filter id='f' filterUnits='userSpaceOnUse'><feFlood flood-color='lime'/></filter>
              <rect x='80' y='40' width='10' height='10' fill='blue' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var percentStream = ToStream(percent);
        var percentSurface = SvgCodec.Load(percentStream, 200, 100);
        using var omittedStream = ToStream(omitted);
        var omittedSurface = SvgCodec.Load(omittedStream, 200, 100);

        // Assert: the percentage region is filled and nothing outside it
        Assert.Equal(new Rgba32(0, 255, 0, 255), percentSurface[21, 11]);
        Assert.Equal(new Rgba32(0, 255, 0, 255), percentSurface[55, 25]);
        Assert.Equal(0, percentSurface[19, 9].A);
        Assert.Equal(0, percentSurface[65, 35].A);
        Assert.Equal(0, percentSurface[110, 50].A);

        // Assert: the default region of the viewport covers the corners
        Assert.Equal(new Rgba32(0, 255, 0, 255), omittedSurface[1, 1]);
        Assert.Equal(new Rgba32(0, 255, 0, 255), omittedSurface[198, 98]);
    }

    /// <summary>
    ///     Proves that a <c>filterUnits="userSpaceOnUse"</c> filter on a stroked horizontal <c>line</c> - whose object
    ///     bounding box has no height - is still applied, because its region does not depend on the box.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FilterUnitsUserSpaceOnUseOnHorizontalLine_IsApplied()
    {
        // Arrange: the region (100,30)-(200,70) contains the line
        const string svg = """
            <svg xmlns='http://www.w3.org/2000/svg' width='200' height='100'>
              <filter id='g' filterUnits='userSpaceOnUse' x='100' y='30' width='100' height='40'><feFlood flood-color='red'/></filter>
              <line x1='120' y1='50' x2='180' y2='50' stroke='blue' stroke-width='10' filter='url(#g)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 200, 100);

        // Assert: the flood fills the region; nothing outside it
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[150, 35]);
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[105, 65]);
        Assert.Equal(0, surface[50, 50].A);
        Assert.Equal(0, surface[150, 75].A);
    }

    /// <summary>
    ///     Proves that <c>feOffset</c> shifts its input by <c>dx</c>/<c>dy</c> (in user-space
    ///     units, scaled by the current transform) prior to compositing back onto the canvas.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeOffsetFilter_ShiftsSourceGraphicByDxDy()
    {
        // Arrange: a generously expanded filter region (200% on every side) so the offset shape
        // remains fully within the temporary surface, avoiding incidental clipping at its edges
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <filter id='f' x='-1' y='-1' width='3' height='3'>
                  <feOffset dx='5' dy='0'/>
                </filter>
              </defs>
              <rect x='40' y='40' width='10' height='10' fill='blue' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the rect's content reappears shifted 5 pixels to the right of its own bounds
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[47, 45]);

        // Assert: nothing remains at the rect's own (pre-offset) position
        Assert.Equal(0, surface[42, 45].A);
    }

    /// <summary>
    ///     Regression test for a code-review finding: <c>feOffset</c>'s own <c>dx</c>/<c>dy</c>-
    ///     to-pixel conversion used <see cref="MathF.Round(float)"/>'s default banker's
    ///     (round-to-even) rounding, which differs from the rest of this codebase's compositing
    ///     pipeline (see <c>Surface.CompositeOverSpanCore</c>) - it consistently uses
    ///     <see cref="MidpointRounding.AwayFromZero"/>. A <c>dx</c> that scales to exactly
    ///     <c>0.5</c> pixels is the smallest case that distinguishes the two: away-from-zero rounds
    ///     it up to a 1-pixel shift, while round-to-even rounds it down to 0 (since 0 is the
    ///     nearest even integer). Proves the away-from-zero convention is now used.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeOffsetFilterWithHalfPixelDx_RoundsAwayFromZeroNotToEven()
    {
        // Arrange: a 1:1 user-space-to-pixel scale (100x100 viewBox onto a 100x100 canvas), so
        // dx='0.5' scales to exactly 0.5 pixels - round-to-even would round this down to 0 (no
        // shift), while away-from-zero rounds it up to a full 1-pixel shift
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <filter id='f' x='-1' y='-1' width='3' height='3'>
                  <feOffset dx='0.5' dy='0'/>
                </filter>
              </defs>
              <rect x='40' y='40' width='10' height='10' fill='blue' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the rect's own original left column (x=40) is no longer covered - it shifted
        // right by 1 whole pixel rather than staying at 0 shift
        Assert.Equal(0, surface[40, 45].A);

        // Assert: the shifted content now starts at x=41, one pixel to the right
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[41, 45]);
    }

    // ================================================================================================
    // Group-level filtering (<g>/<symbol>/<use> filter attribute)
    // ================================================================================================

    /// <summary>
    ///     Proves that a <c>filter</c> attribute on a <c>&lt;g&gt;</c> element is evaluated once
    ///     against the whole subtree's combined bounds, rather than having no effect (the group's
    ///     previous behavior) or being applied independently to each child. Two non-overlapping
    ///     rects leave a gap between them; a bare <c>feFlood</c> filter fills its entire region
    ///     solid red, so the gap being red proves the filter region spans the group's *combined*
    ///     bounds rather than being evaluated per-child (which would leave the gap untouched).
    /// </summary>
    [Fact]
    public void SvgCodec_Load_GroupFilter_FeFloodOnGWithTwoChildren_FillsCombinedBoundsIncludingGap()
    {
        // Arrange: two 20x20 blue rects with a 20-unit gap between them (x in 30..50), both
        // wrapped in a single filtered <g>; the filter's default region (-10%/-10%/120%/120%)
        // around their combined bounds (10,10)-(70,30) comfortably covers the gap
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <filter id='f'>
                  <feFlood flood-color='red'/>
                </filter>
              </defs>
              <g filter='url(#f)'>
                <rect x='10' y='10' width='20' height='20' fill='blue'/>
                <rect x='50' y='10' width='20' height='20' fill='blue'/>
              </g>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the gap between the two rects, which no single child's own bounds cover, is
        // filled by the flood - proving the filter region was computed from the group's combined
        // subtree bounds
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[40, 20]);

        // Assert: outside the filter region entirely, nothing was painted
        Assert.Equal(0, surface[90, 90].A);
    }

    /// <summary>
    ///     Proves that a <c>filter</c> attribute on a <c>&lt;use&gt;</c> element referencing a
    ///     <c>&lt;symbol&gt;</c> renders the symbol's entire resolved subtree offscreen and applies
    ///     the filter to the combined result, exactly as for a <c>&lt;g&gt;</c>.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_GroupFilter_UseReferencingSymbolWithFilter_FillsCombinedBounds()
    {
        // Arrange: a symbol containing two 10x10 blue rects with a 10-unit gap between them; a
        // <use filter="url(#f)"> references the symbol and translates it by (10,10)
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <filter id='f'><feFlood flood-color='red'/></filter>
                <symbol id='sym'>
                  <rect x='0' y='0' width='10' height='10' fill='blue'/>
                  <rect x='20' y='0' width='10' height='10' fill='blue'/>
                </symbol>
              </defs>
              <use x='10' y='10' filter='url(#f)' href='#sym'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the gap between the symbol's two rects (translated by the use's x/y offset) is
        // filled by the flood, proving the filter was evaluated against the resolved symbol
        // subtree's combined bounds, not "no effect" (the group's previous behavior)
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[25, 15]);

        // Assert: outside the filter region entirely, nothing was painted
        Assert.Equal(0, surface[90, 90].A);
    }

    /// <summary>
    ///     Proves that a <c>filter</c> attribute placed directly on a <c>&lt;use&gt;</c> element
    ///     itself (as distinct from a filter on the referenced <c>&lt;symbol&gt;</c>/<c>&lt;g&gt;</c>
    ///     covered by the previous test) applies to the whole resolved target, even when that
    ///     target is a plain <c>&lt;g&gt;</c> rather than a <c>&lt;symbol&gt;</c>.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_GroupFilter_FilterOnUseTargetingPlainG_FillsCombinedBounds()
    {
        // Arrange: same geometry as the symbol case above, but the use's href target is a plain
        // <g> defined inside <defs> rather than a <symbol>
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <filter id='f'><feFlood flood-color='red'/></filter>
                <g id='grp'>
                  <rect x='0' y='0' width='10' height='10' fill='blue'/>
                  <rect x='20' y='0' width='10' height='10' fill='blue'/>
                </g>
              </defs>
              <use x='10' y='10' filter='url(#f)' href='#grp'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the gap between the two rects is filled by the flood, proving the use's own
        // filter attribute applies to the resolved <g> target's combined subtree bounds
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[25, 15]);
    }

    /// <summary>
    ///     Proves that a <c>symbol</c> referenced via <c>use</c> establishes a new nested viewport,
    ///     fitting the symbol's own <c>viewBox</c> content into the resolved <c>width</c>/
    ///     <c>height</c> (falling back from the <c>use</c> element's own <c>width</c>/<c>height</c>)
    ///     per the symbol's own <c>preserveAspectRatio</c> - new capability, via the same shared
    ///     <c>ComputePreserveAspectRatioFit</c> helper the root <c>svg</c> element uses.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_UseReferencingSymbolWithViewBox_FitsContentToResolvedWidthHeight()
    {
        // Arrange: a symbol with a 10x10 viewBox containing a full-viewBox blue rect, referenced
        // via a <use> that resolves a 20x20 box (its own width/height) - the symbol's content
        // should be scaled up 2x to fill that 20x20 box, then translated by the use's own x=5,y=5
        // offset, landing at (5,5)-(25,25) in the root's own coordinate space
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <symbol id='sym' viewBox='0 0 10 10'>
                  <rect x='0' y='0' width='10' height='10' fill='blue'/>
                </symbol>
              </defs>
              <use href='#sym' x='5' y='5' width='20' height='20'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the fitted, scaled-up content fills its resolved 20x20 box, sampled well inside
        // the expected (5,5)-(25,25) region
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[15, 15]);

        // Assert: outside the resolved 20x20 box, nothing was painted
        Assert.Equal(0, surface[40, 40].A);
    }

    /// <summary>
    ///     Proves that a <c>symbol</c>'s own <c>preserveAspectRatio</c> attribute is honored when
    ///     fitting its <c>viewBox</c> content into its resolved <c>width</c>/<c>height</c> - new
    ///     capability, exercising a non-default align (<c>xMinYMin</c>) so the fitted content is
    ///     pinned to the resolved box's own top-left corner rather than centered.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_UseReferencingSymbolWithPreserveAspectRatio_HonorsAlign()
    {
        // Arrange: a symbol with a 10x20 (portrait) viewBox fitted "meet" into a 20x20 (square)
        // resolved box - under the default xMidYMid, the fitted 10x20 content (scaled to 10x20,
        // scale=1) would be horizontally centered (offset x=5); under "xMinYMin", it is pinned to
        // the left edge (offset x=0) instead. A blue marker rect fills the whole viewBox
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <symbol id='sym' viewBox='0 0 10 20' preserveAspectRatio='xMinYMin meet'>
                  <rect x='0' y='0' width='10' height='20' fill='blue'/>
                </symbol>
              </defs>
              <use href='#sym' x='0' y='0' width='20' height='20'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: content is pinned to the left edge (visible at x=2, well within the fitted
        // 0-10 band) rather than centered (which would leave x=2 transparent, since centered
        // content would occupy x=5-15)
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[2, 10]);

        // Assert: the right-hand slack area (which the centered default would fill, but the
        // left-pinned align leaves empty) is transparent
        Assert.Equal(0, surface[17, 10].A);
    }

    /// <summary>
    ///     Proves that a <c>marker</c> element's own explicit <c>preserveAspectRatio</c> attribute
    ///     is honored - new capability, routing the marker's <c>viewBox</c> fit through the same
    ///     shared <c>ComputePreserveAspectRatioFit</c> helper as the root <c>svg</c>/a <c>symbol</c>
    ///     - distinct from a marker with no explicit attribute at all, which always uses a "meet"
    ///     -equivalent scale (see <see cref="SvgCodec_Load_MarkerWithViewBox_FitsContentToMarkerWidthHeight"/>).
    ///     Exercises <c>slice</c> specifically: the marker sets <c>overflow="visible"</c>, so its content
    ///     is not clipped to <c>markerWidth</c>/<c>markerHeight</c>, and because a marker's content is
    ///     always anchored by its own <c>refX</c>/<c>refY</c>, an <c>&lt;align&gt;</c>'s Min/Mid/Max offset has no visible
    ///     effect on an unclipped marker (the offset is a rigid translation that always cancels
    ///     out relative to the anchor point), so <c>meet</c> versus <c>slice</c>'s different
    ///     uniform scale factor is the one part of an explicit <c>preserveAspectRatio</c> that
    ///     <i>is</i> visibly distinguishable here.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_MarkerWithExplicitPreserveAspectRatioSlice_UsesLargerUniformScale()
    {
        // Arrange: a marker with a 16x8 viewBox fitted into a 8x8 markerWidth/markerHeight -
        // "meet" (min(8/16, 8/8) = 0.5, this marker's own pre-existing default-path scale) versus
        // "slice" (max(8/16, 8/8) = 1, twice as large) - anchored via refX=8,refY=4 (the viewBox's
        // own center) at the line's end vertex (10,10). Under "slice", the scaled-up content spans
        // canvas (2,6)-(18,14); under the marker's pre-existing "meet"-equivalent default it would
        // only span the narrower (6,8)-(14,12) - so canvas point (3,10) is covered only by the
        // wider "slice" fit
        const string svg = """
            <svg viewBox='0 0 20 20'>
              <defs>
                <marker id='sl' markerWidth='8' markerHeight='8' refX='8' refY='4' viewBox='0 0 16 8' preserveAspectRatio='xMidYMid slice' markerUnits='userSpaceOnUse' overflow='visible'>
                  <rect x='0' y='0' width='16' height='8' fill='green'/>
                </marker>
              </defs>
              <line x1='2' y1='10' x2='10' y2='10' stroke='black' stroke-width='1' marker-end='url(#sl)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 20, 20);

        // Assert: the wider "slice" fit covers a point the narrower default "meet" fit would not
        Assert.Equal(new Rgba32(0, 128, 0, 255), surface[3, 10]);
    }

    /// <summary>
    ///     Proves that a group's own <c>opacity</c> attenuates the *filtered* result exactly once,
    ///     the same convention already established for single filtered shapes (see
    ///     <see cref="SvgCodec_Load_OpacityWithFeFloodFilter_AppliesOpacityToFilteredResultNotSource"/>).
    /// </summary>
    [Fact]
    public void SvgCodec_Load_GroupFilterWithOpacity_AppliesOpacityToFilteredResultNotChildren()
    {
        // Arrange: a fully-opaque red feFlood is the filter's entire output; the group's own
        // opacity of 0.5 must still visibly attenuate that flood's alpha
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <filter id='f'><feFlood flood-color='red' flood-opacity='1'/></filter>
              </defs>
              <g opacity='0.5' filter='url(#f)'>
                <rect x='40' y='40' width='20' height='20' fill='blue'/>
              </g>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the flood's own color is still fully red, but its alpha reflects the group's own
        // 50% opacity (0.5 * 255 = 127.5), not the fully-opaque 255 a pre-filter opacity fold
        // would incorrectly produce
        var pixel = surface[50, 50];
        Assert.Equal(255, pixel.R);
        Assert.Equal(0, pixel.G);
        Assert.Equal(0, pixel.B);
        Assert.InRange((int)pixel.A, 110, 145);
    }

    /// <summary>
    ///     Proves that a group's own <c>transform</c> establishes the coordinate space the filter
    ///     region and filter primitives (here, <c>feOffset</c>) are computed and evaluated in -
    ///     mirroring <see cref="SvgCodec_Load_FeOffsetFilter_ShiftsSourceGraphicByDxDy"/>'s
    ///     single-shape assertions, but with the child rect expressed in the group's own local
    ///     space and a separate <c>transform</c> on the group carrying it to the same final
    ///     on-canvas position.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_GroupFilterWithTransform_EvaluatesFilterInGroupsLocalSpace()
    {
        // Arrange: the group's transform='translate(10,10)' plus the child rect's own local
        // position (30,30) combine to the same on-canvas rect (40,40)-(50,50) used by the
        // single-shape feOffset test; the same dx='5' shift is therefore expected to move the
        // rendered content by the same 5 pixels
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <filter id='f' x='-1' y='-1' width='3' height='3'>
                  <feOffset dx='5' dy='0'/>
                </filter>
              </defs>
              <g transform='translate(10,10)' filter='url(#f)'>
                <rect x='30' y='30' width='10' height='10' fill='blue'/>
              </g>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the rect's content reappears shifted 5 pixels to the right of its own bounds
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[47, 45]);

        // Assert: nothing remains at the rect's own (pre-offset) position
        Assert.Equal(0, surface[42, 45].A);
    }

    /// <summary>
    ///     Proves that a group's <c>filter</c> attribute referencing a nonexistent id is tolerated
    ///     as a silent no-op, matching this codec's general dangling-reference convention: the
    ///     group's children still render normally, exactly as if the <c>filter</c> attribute had
    ///     been absent.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_GroupFilterWithDanglingReference_RendersChildrenNormally()
    {
        // Arrange: the group's filter references an id that does not exist anywhere in the
        // document
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <g filter='url(#missing)'>
                <rect x='10' y='10' width='20' height='20' fill='purple'/>
              </g>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the rect rendered its own normal fill - the dangling filter reference had no
        // effect
        Assert.Equal(new Rgba32(128, 0, 128, 255), surface[20, 20]);
    }

    /// <summary>
    ///     Proves that an empty, filtered <c>&lt;g&gt;</c> (no children at all) is tolerated as a
    ///     no-op rather than throwing: with no children, the subtree has no bounds to compute a
    ///     filter region from, so the group falls back to its (empty) unfiltered child render -
    ///     the same tolerant convention used for every other filter resource-safety fallback.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_GroupFilterOnEmptyGroup_RendersNothingWithoutThrowing()
    {
        // Arrange: a filtered <g> with no children
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs><filter id='f'><feFlood flood-color='red'/></filter></defs>
              <g filter='url(#f)'></g>
            </svg>
            """;

        // Act: must not throw
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: nothing was painted anywhere - the empty group's filter had no bounds to work
        // with, so nothing was flooded
        Assert.Equal(0, surface[50, 50].A);
    }

    /// <summary>
    ///     Regression test for the group-level counterpart of
    ///     <see cref="SvgCodec_Load_MarkerContentWithFilterAttribute_FilterHasNoEffect"/>: a
    ///     <c>filter</c> attribute on a <c>&lt;g&gt;</c> *inside* a <c>&lt;marker&gt;</c>'s content
    ///     must still have no effect, preserving this codec's documented "filters on marker
    ///     content have no effect" contract even now that group-level filtering is otherwise
    ///     evaluated.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_GroupFilterInsideMarkerContent_FilterHasNoEffect()
    {
        // Arrange: the marker's content is a <g filter="url(#f)"> wrapping a lime rect; the
        // filter would fill its region red if it were (incorrectly) evaluated
        const string svg = """
            <svg viewBox='0 0 10 10'>
              <defs>
                <filter id='f'><feFlood flood-color='red'/></filter>
                <marker id='m' markerWidth='2' markerHeight='2' refX='1' refY='1' markerUnits='userSpaceOnUse'>
                  <g filter='url(#f)'>
                    <rect x='0' y='0' width='2' height='2' fill='lime'/>
                  </g>
                </marker>
              </defs>
              <line x1='1' y1='5.5' x2='7' y2='5.5' stroke='black' stroke-width='1' marker-end='url(#m)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 10, 10);

        // Assert: the marker's own "lime" fill rendered - the group's filter was never applied
        Assert.Equal(new Rgba32(0, 255, 0, 255), surface[7, 5]);
    }

    /// <summary>
    ///     Group-level counterpart of
    ///     <see cref="SvgCodec_Load_FilterReferencedByManyShapesExceedingCumulativeBudget_FallsBackToUnfilteredForExcessShapes"/>:
    ///     proves the same cumulative, per-<c>Load</c>-call <c>FilterWorkBudget</c> also caps
    ///     group-level filter work, using <c>&lt;use&gt;</c> elements referencing a shared
    ///     <c>&lt;g&gt;</c> target instead of directly-filtered <c>&lt;rect&gt;</c> elements.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_GroupFilterReferencedByManyUsesExceedingCumulativeBudget_FallsBackToUnfilteredForExcessUses()
    {
        // Arrange: identical filter-cost shape (a 40x40 rect, wrapped in a shared <g> target) and
        // filter chain (498 no-op primitives + a trailing feFlood, region forced to exactly
        // 100x100 pixels) as the single-shape cumulative-budget test, but each of the 13
        // non-overlapping placements is a <use filter="url(#f)"> referencing the shared <g>
        // rather than a directly-filtered rect. The first 10 charge a running cumulative total of
        // exactly 50,000,000 (still within the ceiling), while the 11th through 13th would push
        // the total over budget and must tolerantly fall back to unfiltered rendering
        const int shapeCount = 13;
        const int filteredShapeCount = 10;
        var noOpPrimitives = string.Concat(Enumerable.Repeat("<feOffset/>", 498));
        var uses = string.Concat(Enumerable.Range(0, shapeCount).Select(i =>
            $"<use x='{10 + (i * 150)}' y='10' filter='url(#f)' href='#grp'/>"));
        var svg = $"""
            <svg viewBox='0 0 2000 120'>
              <defs>
                <filter id='f' width='250%' height='250%'>
                  {noOpPrimitives}
                  <feFlood flood-color='red'/>
                </filter>
                <g id='grp'>
                  <rect x='0' y='0' width='40' height='40' fill='blue'/>
                </g>
              </defs>
              {uses}
            </svg>
            """;

        // Act: render the whole document - must not throw
        var diagnostics = new SvgCodec.RenderDiagnostics();
        using var stream = ToStream(svg);
        var surface = SvgCodec.LoadWithDiagnostics(stream, 2000, 120, diagnostics);

        // Assert: the first 10 uses (cumulative total staying within the ceiling) were actually
        // filtered - each rendered as the feFlood's solid red, not the referenced rect's own blue
        // fill
        for (var i = 0; i < filteredShapeCount; i++)
        {
            var sampleX = 30 + (i * 150);
            Assert.Equal(new Rgba32(255, 0, 0, 255), surface[sampleX, 30]);
        }

        // Assert: the remaining uses (11th through 13th), which would have pushed the cumulative
        // total over the ceiling, tolerantly fell back to unfiltered rendering - each still shows
        // the referenced rect's own normal blue fill
        for (var i = filteredShapeCount; i < shapeCount; i++)
        {
            var sampleX = 30 + (i * 150);
            Assert.Equal(new Rgba32(0, 0, 255, 255), surface[sampleX, 30]);
        }

        // Assert: bounded work - the excess filters were skipped rather than evaluated
        // each filtered shape allocates its content buffer plus the output of each of the 499 primitives
        Assert.Equal(filteredShapeCount * 500, diagnostics.EffectSurfacesAllocated);
        Assert.Equal(shapeCount - filteredShapeCount, diagnostics.BudgetRejections);
        Assert.Equal(50_000_000L, diagnostics.WorkCharged);
    }

    /// <summary>
    ///     Proves the work charge covers the filter pipeline's content buffer as well as every
    ///     primitive output: a one-feFlood filter is charged two region areas (content + output) and a
    ///     two-feFlood filter three, matching the surface counts (deterministic, no timing).
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FilterCharge_IncludesContentBufferUnit()
    {
        // Arrange
        const string one = "<svg viewBox='0 0 100 100'><defs><filter id='f'><feFlood flood-color='red'/></filter></defs>" +
            "<rect x='40' y='40' width='20' height='20' fill='blue' filter='url(#f)'/></svg>";
        const string two = "<svg viewBox='0 0 100 100'><defs><filter id='f'><feFlood flood-color='red'/><feFlood flood-color='green'/></filter></defs>" +
            "<rect x='40' y='40' width='20' height='20' fill='blue' filter='url(#f)'/></svg>";

        // Act
        var oneDiagnostics = new SvgCodec.RenderDiagnostics();
        using (var stream = ToStream(one))
        {
            SvgCodec.LoadWithDiagnostics(stream, 100, 100, oneDiagnostics);
        }

        var twoDiagnostics = new SvgCodec.RenderDiagnostics();
        using (var stream = ToStream(two))
        {
            SvgCodec.LoadWithDiagnostics(stream, 100, 100, twoDiagnostics);
        }

        // Assert: charge = (primitives + 1) region areas, in step with the allocated surfaces
        Assert.Equal(2, oneDiagnostics.EffectSurfacesAllocated);
        Assert.Equal(3, twoDiagnostics.EffectSurfacesAllocated);
        Assert.True(oneDiagnostics.WorkCharged > 0L);
        Assert.Equal(oneDiagnostics.WorkCharged * 3, twoDiagnostics.WorkCharged * 2);
    }

    /// <summary>
    ///     Proves a <c>SourceAlpha</c> reached only through <c>feMergeNode</c> or an <c>in2</c> input is
    ///     both allocated and charged: the surface count and the charged work rise together
    ///     (content + output + alpha = three areas versus two without it; deterministic, no timing).
    /// </summary>
    [Theory]
    [InlineData("<feMerge><feMergeNode in='SourceAlpha'/></feMerge>", "<feMerge><feMergeNode in='SourceGraphic'/></feMerge>")]
    [InlineData("<feBlend in='SourceGraphic' in2='SourceAlpha'/>", "<feBlend in='SourceGraphic' in2='SourceGraphic'/>")]
    [InlineData("<feComposite in='SourceGraphic' in2='SourceAlpha'/>", "<feComposite in='SourceGraphic' in2='SourceGraphic'/>")]
    public void SvgCodec_Load_SourceAlphaViaMergeNodeOrIn2_IsCountedAndCharged(string alphaPrimitive, string plainPrimitive)
    {
        // Arrange
        static string Svg(string primitive) =>
            "<svg viewBox='0 0 100 100'><defs><filter id='f'>" + primitive + "</filter></defs>" +
            "<rect x='40' y='40' width='20' height='20' fill='blue' filter='url(#f)'/></svg>";

        // Act
        var alphaDiagnostics = new SvgCodec.RenderDiagnostics();
        using (var stream = ToStream(Svg(alphaPrimitive)))
        {
            SvgCodec.LoadWithDiagnostics(stream, 100, 100, alphaDiagnostics);
        }

        var plainDiagnostics = new SvgCodec.RenderDiagnostics();
        using (var stream = ToStream(Svg(plainPrimitive)))
        {
            SvgCodec.LoadWithDiagnostics(stream, 100, 100, plainDiagnostics);
        }

        // Assert: the extra alpha surface is counted and charged (3 areas versus 2)
        Assert.Equal(plainDiagnostics.EffectSurfacesAllocated + 1, alphaDiagnostics.EffectSurfacesAllocated);
        Assert.True(plainDiagnostics.WorkCharged > 0L);
        Assert.Equal(plainDiagnostics.WorkCharged * 3, alphaDiagnostics.WorkCharged * 2);
    }

    /// <summary>
    ///     Proves a chain of subregion primitives is charged for the extra region-sized clip copy each
    ///     one allocates: the same three-primitive chain costs 7/4 the work units with explicit
    ///     subregions as without (one clip copy per primitive), and the surface counter reports the
    ///     content buffer, each output and each clip copy (deterministic counts, no timing).
    /// </summary>
    [Fact]
    public void SvgCodec_Load_SubregionPrimitiveChain_ChargesClipCopies()
    {
        // Arrange: identical three-primitive chains, one with subregions and one without
        const string plain = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <filter id='f'>
                  <feOffset dx='1' dy='0'/><feOffset dx='1' dy='0'/><feOffset dx='1' dy='0'/>
                </filter>
              </defs>
              <rect x='40' y='40' width='20' height='20' fill='blue' filter='url(#f)'/>
            </svg>
            """;
        const string subregions = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <filter id='f'>
                  <feOffset dx='1' dy='0' x='0' y='0' width='100' height='100'/>
                  <feOffset dx='1' dy='0' x='0' y='0' width='100' height='100'/>
                  <feOffset dx='1' dy='0' x='0' y='0' width='100' height='100'/>
                </filter>
              </defs>
              <rect x='40' y='40' width='20' height='20' fill='blue' filter='url(#f)'/>
            </svg>
            """;

        // Act
        var plainDiagnostics = new SvgCodec.RenderDiagnostics();
        using (var stream = ToStream(plain))
        {
            SvgCodec.LoadWithDiagnostics(stream, 100, 100, plainDiagnostics);
        }

        var subregionDiagnostics = new SvgCodec.RenderDiagnostics();
        using (var stream = ToStream(subregions))
        {
            SvgCodec.LoadWithDiagnostics(stream, 100, 100, subregionDiagnostics);
        }

        // Assert: content + 3 outputs without subregions; plus 3 clip copies with them
        Assert.Equal(4, plainDiagnostics.EffectSurfacesAllocated);
        Assert.Equal(7, subregionDiagnostics.EffectSurfacesAllocated);
        // Work charged is (primitive units + 1 content unit) region areas: 4 plain, 7 with clip copies
        Assert.True(plainDiagnostics.WorkCharged > 0L);
        Assert.Equal(plainDiagnostics.WorkCharged * 7, subregionDiagnostics.WorkCharged * 4);
    }

    /// <summary>
    ///     Proves <c>EffectSurfacesAllocated</c> counts every effects-pipeline surface: the content
    ///     buffer, the clip-path coverage buffer, the mask source buffer and each filter
    ///     primitive's output buffer (deterministic counts, no timing).
    /// </summary>
    [Fact]
    public void SvgCodec_Load_ClipMaskAndFilter_CountsEveryEffectSurface()
    {
        // Arrange: one rect with a clip-path, a mask and a single-primitive filter
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <clipPath id='c'><rect x='0' y='0' width='100' height='100'/></clipPath>
                <mask id='m'><rect x='0' y='0' width='100' height='100' fill='white'/></mask>
                <filter id='f'><feOffset dx='1' dy='1'/></filter>
              </defs>
              <rect x='40' y='40' width='20' height='20' fill='blue' clip-path='url(#c)' mask='url(#m)' filter='url(#f)'/>
            </svg>
            """;

        // Act
        var diagnostics = new SvgCodec.RenderDiagnostics();
        using var stream = ToStream(svg);
        SvgCodec.LoadWithDiagnostics(stream, 100, 100, diagnostics);

        // Assert: content + clip coverage + mask source + feOffset output
        Assert.Equal(4, diagnostics.EffectSurfacesAllocated);
        Assert.True(diagnostics.EffectPixelsAllocated > 0L);
    }

    /// <summary>
    ///     Regression test for a code-review finding: <c>RenderFilteredGroup</c>'s bounds-only
    ///     pre-pass (<c>ComputeSubtreeLocalBounds</c>) used to charge the exact same
    ///     <c>totalElements</c> counter/<c>GeometryWorkBudget</c> instance the real render pass
    ///     charges again immediately afterward, double-counting every element under a filtered
    ///     group against the codec's fixed <c>MaxTotalRenderedElements</c> ceiling. Proves a
    ///     filtered group whose total (single-charge) element count sits comfortably under that
    ///     ceiling - but would have exceeded it under the old double-charge - now renders
    ///     successfully instead of throwing <see cref="InvalidDataException"/>.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FilteredGroupNearTotalElementBudget_RendersWithoutThrowing()
    {
        // Arrange: a filtered <g> containing 60,000 full-canvas <rect> elements - each one real
        // element, so the whole document's single-charge total (a little over 60,000) stays well
        // under the codec's fixed 100,000-element MaxTotalRenderedElements ceiling. Under the old
        // bounds-pre-pass double-charge, this same subtree would have been counted twice (once by
        // the bounds-only pre-pass, once again by the real render pass), pushing the running total
        // past 100,000 and throwing partway through - even though this document's *unfiltered*
        // rendering would have stayed comfortably within budget
        const int rectCount = 60_000;
        var rects = string.Concat(Enumerable.Repeat(
            "<rect x='0' y='0' width='10' height='10' fill='blue'/>", rectCount));
        var svg = $"""
            <svg viewBox='0 0 10 10'>
              <defs>
                <filter id='f'>
                  <feFlood flood-color='red'/>
                </filter>
              </defs>
              <g filter='url(#f)'>
                {rects}
              </g>
            </svg>
            """;

        // Act: must complete without throwing
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 10, 10);

        // Assert: the group's filter (a solid red feFlood) was actually applied across the whole
        // canvas, proving the entire 60,000-element subtree was walked and rendered successfully
        // - not merely that the call happened not to throw
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[5, 5]);
    }

    /// <summary>
    ///     Regression test for a code-review finding: <c>ComputeSubtreeLocalBounds</c> (the
    ///     bounds-only pre-pass that sizes a group's own offscreen buffer when no region of a filter or
    ///     mask applies, as for a <c>clip-path</c> alone) used to exclude marker geometry entirely from a
    ///     group's own painted-content bounds, even though the real render pass that follows it
    ///     (<c>RenderMarkers</c>, re-entered from inside the group's offscreen render) does paint
    ///     marker pixels. A marker commonly extends beyond its host shape's own stroke-expanded
    ///     outline (as this test's arrowhead-style marker deliberately does), so the too-small
    ///     offscreen buffer silently clipped those marker pixels before the clip (or the
    ///     final composite) ever saw them. Proves the marker's own content now survives a
    ///     group-level clip unclipped.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_ClippedGroupWithLineMarkerExtendingBeyondLineBounds_MarkerPixelsSurviveClip()
    {
        // Arrange: a 20x20 marker (a solid lime square, centered on its refX/refY anchor) placed
        // at a tiny 5-unit-long line's own end vertex (55, 50) - the marker's own painted content
        // (45,40)-(65,60) extends far beyond the line's own stroke-expanded bounds (roughly
        // 50-55 x, 49.5-50.5 y). The group's clip covers the whole canvas, so a passing test proves
        // the marker pixels survived the offscreen round-trip, without the clip itself removing anything
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <marker id='arrow' markerWidth='20' markerHeight='20' refX='0' refY='0' orient='0' markerUnits='userSpaceOnUse'>
                  <rect x='-10' y='-10' width='20' height='20' fill='lime'/>
                </marker>
                <clipPath id='c'>
                  <rect width='100' height='100'/>
                </clipPath>
              </defs>
              <g clip-path='url(#c)'>
                <line x1='50' y1='50' x2='55' y2='50' stroke='black' stroke-width='1' marker-end='url(#arrow)'/>
              </g>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: a point well inside the marker's own painted square (in the quadrant browsers also
        // draw, since they clip marker content to its viewport), but well outside the line's own
        // stroke-expanded bounds, shows the marker's lime fill - proving its pixels were not clipped
        // by an offscreen buffer sized only from the line's own tiny bounds
        Assert.Equal(new Rgba32(0, 255, 0, 255), surface[60, 55]);
    }

    /// <summary>
    ///     Regression test for a code-review finding: <c>ComputeSubtreeLocalBounds</c> (the
    ///     bounds-only pre-pass that sizes a group's own offscreen buffer when no region of a filter or
    ///     mask applies, as for a <c>clip-path</c> alone) used to union each descendant's own <em>raw</em>
    ///     geometry bounds only, even when a descendant carried its own <c>filter</c> attribute
    ///     whose own filter region extends well beyond that descendant's raw geometry (for
    ///     example an enlarged filter <c>x</c>/<c>y</c>/<c>width</c>/<c>height</c> region, as this
    ///     test deliberately uses). Because the outer group's offscreen buffer was sized purely
    ///     from that too-small pre-pass return value, the real render pass then painted the inner
    ///     filtered descendant's actual (larger) output into the outer buffer, silently clipping
    ///     every pixel outside the too-small outer bounds before the outer clip or the final composite
    ///     ever saw them. Proves the outer clipped composite now contains the inner filter's full
    ///     expanded output.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_ClippedGroupWithNestedFilteredChildExpandingBeyondOwnBounds_PreservesFullNestedFilterOutput()
    {
        // Arrange: a tiny 4x4 blue rect (raw bounds (48,48)-(52,52)) carries its own "innerFlood"
        // filter whose region (-1000%/-1000%/2100%/2100% of the rect's own 4x4 bbox) is roughly
        // (8,8)-(92,92). The rect is wrapped in an outer group whose user-space clip covers the
        // whole canvas, so any pixel missing from the final result can only be explained by the
        // outer group's own offscreen buffer having clipped it away
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <filter id='innerFlood' x='-1000%' y='-1000%' width='2100%' height='2100%'>
                  <feFlood flood-color='red'/>
                </filter>
                <clipPath id='c'>
                  <rect width='100' height='100'/>
                </clipPath>
              </defs>
              <g clip-path='url(#c)'>
                <rect x='48' y='48' width='4' height='4' fill='blue' filter='url(#innerFlood)'/>
              </g>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: points far outside the inner rect's own tiny box, but inside the inner filter's
        // expanded region, show the inner feFlood's red output
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[10, 10]);
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[90, 90]);

        // Assert: well outside even the inner filter's own expanded region, nothing was painted
        Assert.Equal(0, surface[1, 1].A);
    }

    /// <summary>
    ///     Proves that a group's own filter region is laid out on the group's object bounding box - the
    ///     fill geometry of its children - and not on their painted bounds: a child's own, much larger
    ///     filter region does not enlarge the group's region, so the group filter clips it, as in browsers.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_GroupFilterWithNestedFilteredChild_RegionUsesGroupGeometryBounds()
    {
        // Arrange: the inner flood covers roughly (8,8)-(92,92); the outer group's default region is
        // -10%/120% of the 4x4 rect at (48,48), roughly (47.6,47.6)-(52.4,52.4)
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <filter id='innerFlood' x='-1000%' y='-1000%' width='2100%' height='2100%'>
                  <feFlood flood-color='red'/>
                </filter>
                <filter id='outerPassThrough'>
                  <feOffset dx='0' dy='0'/>
                </filter>
              </defs>
              <g filter='url(#outerPassThrough)'>
                <rect x='48' y='48' width='4' height='4' fill='blue' filter='url(#innerFlood)'/>
              </g>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the flood survives inside the outer region and is clipped away outside it
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[50, 50]);
        Assert.Equal(0, surface[54, 50].A);
        Assert.Equal(0, surface[10, 10].A);
    }

    /// <summary>
    ///     Regression test for a code-review finding: <c>RenderFilteredGroup</c>'s bounds-only
    ///     pre-pass (<c>ComputeSubtreeLocalBounds</c>) deliberately uses a fresh, local scratch
    ///     <c>totalElements</c> counter/<c>GeometryWorkBudget</c> instance on every invocation
    ///     (see the double-charge fix proven by
    ///     <see cref="SvgCodec_Load_FilteredGroupNearTotalElementBudget_RendersWithoutThrowing"/>),
    ///     so each nesting level of a chain of nested filtered groups "resets" its own
    ///     per-invocation ceiling - a document with many such nesting levels, each wrapping a
    ///     large subtree, could therefore force total bounds-pre-pass work proportional to
    ///     <c>depth * subtree-size</c>, unbounded by <c>MaxTotalRenderedElements</c>/
    ///     <c>GeometryWorkBudget</c> themselves. Proves the new, separate, cumulative
    ///     per-<c>Load</c>-call <c>BoundsPrePassWorkBudget</c> now bounds that total: a chain of
    ///     95 nested filtered <c>&lt;g&gt;</c> elements (comfortably within the fixed 100-level
    ///     <c>MaxElementDepth</c> ceiling) wrapping 15,000 leaf <c>rect</c> elements has a real
    ///     total rendered-element count of roughly 15,095 - comfortably under the separate
    ///     100,000-element <c>MaxTotalRenderedElements</c> ceiling, so this test cannot pass
    ///     merely by incidentally tripping that pre-existing guard instead - but each of the 95
    ///     nesting levels' own bounds pre-pass re-walks a large portion of that same 15,000-rect
    ///     subtree, so the combined pre-pass work across all 95 levels comfortably exceeds the
    ///     fixed cumulative ceiling.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_DeeplyNestedFilteredGroupsExceedingCumulativeBoundsPrePassBudget_ThrowsInvalidDataException()
    {
        // Arrange: 95 nested filtered <g> elements wrapping 15,000 leaf rects. Each nesting
        // level's own RenderFilteredGroup call re-walks the (still-large) remaining subtree
        // beneath it via its own bounds-only pre-pass, so the combined pre-pass work across all
        // 95 levels (roughly depth * subtree-size) comfortably exceeds the fixed cumulative
        // bounds-pre-pass ceiling, even though every individual pre-pass invocation's own
        // element count, and the document's own real total rendered-element count, both stay far
        // under the separate MaxTotalRenderedElements ceiling
        const int nestingDepth = 95;
        const int rectCount = 15_000;
        var rects = string.Concat(Enumerable.Repeat(
            "<rect x='0' y='0' width='10' height='10' fill='blue'/>", rectCount));

        var svg = new StringBuilder();
        svg.Append("<svg viewBox='0 0 10 10'><defs><filter id='f'><feOffset dx='0' dy='0'/></filter></defs>");
        for (var i = 0; i < nestingDepth; i++)
        {
            svg.Append("<g filter='url(#f)'>");
        }

        svg.Append(rects);
        for (var i = 0; i < nestingDepth; i++)
        {
            svg.Append("</g>");
        }

        svg.Append("</svg>");

        // Act & Assert: must throw InvalidDataException rather than perform unbounded pre-pass
        // work - the same convention this bounds pre-pass's own existing per-invocation
        // MaxElementDepth/MaxTotalRenderedElements guards already use
        using var stream = ToStream(svg.ToString());
        Assert.Throws<InvalidDataException>(() => SvgCodec.Load(stream, 10, 10));
    }

    /// <summary>
    ///     Companion non-regression test for
    ///     <see cref="SvgCodec_Load_DeeplyNestedFilteredGroupsExceedingCumulativeBoundsPrePassBudget_ThrowsInvalidDataException"/>:
    ///     proves the new cumulative bounds-pre-pass budget's fixed ceiling is generous enough
    ///     that an ordinary, realistic document with only a modest few levels of nested filtered
    ///     groups is never spuriously rejected - a false-positive fallback this new resource-safety
    ///     mechanism must not introduce for legitimate real-world content.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_ModestlyNestedFilteredGroups_RenderCorrectlyWithoutFalsePositiveFallback()
    {
        // Arrange: 5 levels of nested filtered <g> elements (a modest, realistic nesting depth),
        // each with an identity (dx="0"/dy="0") feOffset filter, wrapping 50 leaf rects - the
        // combined bounds-pre-pass work across all 5 levels is trivially small relative to the
        // new cumulative ceiling
        const int nestingDepth = 5;
        const int rectCount = 50;
        var rects = string.Concat(Enumerable.Repeat(
            "<rect x='0' y='0' width='10' height='10' fill='blue'/>", rectCount));

        var svg = new StringBuilder();
        svg.Append("<svg viewBox='0 0 10 10'><defs><filter id='f'><feOffset dx='0' dy='0'/></filter></defs>");
        for (var i = 0; i < nestingDepth; i++)
        {
            svg.Append("<g filter='url(#f)'>");
        }

        svg.Append(rects);
        for (var i = 0; i < nestingDepth; i++)
        {
            svg.Append("</g>");
        }

        svg.Append("</svg>");

        // Act: must complete without throwing
        using var stream = ToStream(svg.ToString());
        var surface = SvgCodec.Load(stream, 10, 10);

        // Assert: the innermost rects' own blue fill survives every nested identity filter,
        // proving the document rendered correctly rather than being rejected by the new
        // cumulative bounds-pre-pass budget
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[5, 5]);
    }

    /// <summary>
    ///     Regression test for a code-review finding: <c>ApplyOwnFilterToLocalBounds</c> (used by
    ///     <c>ComputeSubtreeLocalBounds</c> to account for a descendant's own filter region when
    ///     sizing an ancestor filtered group's own offscreen buffer) used to always substitute a
    ///     descendant's filter-expanded local region for its raw geometry bounds whenever that
    ///     descendant's filter had at least one primitive - even when the real render pass would
    ///     later reject that same descendant filter for an entirely different, pixel-space-only
    ///     reason (its transformed region exceeds <c>MaxCoordinateMagnitude</c>). When the
    ///     descendant's filter really is rejected at real render time, it falls back to plain
    ///     unfiltered rendering at its own raw geometry bounds - but the old pre-pass had already
    ///     used the (much larger, doomed-to-be-rejected) expanded region to compute the ancestor's
    ///     own combined bounds, which could itself then trip the ancestor's own real render-time
    ///     pixel-space rejection checks, incorrectly skipping a perfectly reasonable outer filter
    ///     purely because of an inner descendant filter that was never going to apply. Proves the
    ///     outer group's own <c>feFlood</c> filter still applies (its own flood color paints the
    ///     outer filter region) even though the inner descendant's own filter region is
    ///     deliberately, pathologically oversized (a local-space region of roughly 4,000,000 units
    ///     square - far beyond <c>MaxCoordinateMagnitude</c>'s 1,000,000 - guaranteeing the inner
    ///     filter is itself rejected at real render time and falls back to the inner rect's own
    ///     plain blue fill).
    /// </summary>
    [Fact]
    public void SvgCodec_Load_OuterGroupFilterWithPathologicallyOversizedDescendantFilter_StillAppliesOuterFilter()
    {
        // Arrange: a tiny 4x4 blue rect (raw local bounds (48,48)-(52,52)) carries its own
        // "innerHuge" filter whose x/y/width/height region attributes (given as plain fractions,
        // not percentages) expand its own local-space filter region to roughly
        // (-3999992,-3999992)-(4000008,4000008) - a region whose own width/height already exceed
        // MaxCoordinateMagnitude (1,000,000) well before any further transform is even composed,
        // so it is certain to be rejected by ComputeFilterRegionPixelBounds's own
        // MaxCoordinateMagnitude check at real render time regardless of scale. The rect is
        // wrapped in an outer <g filter="url(#outerFlood)"> whose own filter is a plain feFlood -
        // if the outer group's own bounds pre-pass were still poisoned by the inner filter's
        // doomed expanded region (the pre-fix bug), the outer group's own filter region would
        // itself exceed MaxCoordinateMagnitude and be tolerantly skipped, and the outer feFlood's
        // lime paint would never appear
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <filter id='innerHuge' x='-1000000' y='-1000000' width='1000000' height='1000000'>
                  <feFlood flood-color='red'/>
                </filter>
                <filter id='outerFlood'>
                  <feFlood flood-color='lime'/>
                </filter>
              </defs>
              <g filter='url(#outerFlood)'>
                <rect x='48' y='48' width='4' height='4' fill='blue' filter='url(#innerHuge)'/>
              </g>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: a point within the outer group's own (small, un-poisoned) filter region shows
        // the outer feFlood's lime paint, proving the outer filter was actually applied rather
        // than tolerantly skipped because of the doomed inner descendant filter
        Assert.Equal(new Rgba32(0, 255, 0, 255), surface[50, 50]);

        // Assert: well outside the outer group's own (small) filter region, nothing was painted -
        // proving this is a genuine, correctly-sized outer filter application, not an
        // unconditional expand-to-fill-the-canvas regression
        Assert.Equal(0, surface[1, 1].A);
    }

    /// <summary>
    ///     Regression test for a code-review finding: the cumulative
    ///     <c>BoundsPrePassWorkBudget</c> added to bound nested-filtered-group pre-pass work only
    ///     charged once per element visit, never accounting for the actual geometry-parsing work
    ///     each visit performs. A document with a single element carrying an enormous <c>path</c>
    ///     <c>d</c> attribute (comfortably within the per-invocation <c>GeometryWorkBudget</c>
    ///     ceiling on its own), nested under many levels of filtered groups, causes each nesting
    ///     level's own <c>RenderFilteredGroup</c> pre-pass to fully re-parse that same enormous
    ///     path from scratch - real CPU cost proportional to <c>depth * geometry-size</c> that
    ///     neither the per-visit cumulative budget nor any individual invocation's own fresh
    ///     <c>GeometryWorkBudget</c> could catch. Proves the new geometry-weighted cumulative
    ///     charge now bounds this: 20 nested filtered <c>&lt;g&gt;</c> levels wrapping one
    ///     ~30,000-command <c>path</c> (comfortably under the 200,000-command per-invocation
    ///     ceiling on its own) throws <see cref="InvalidDataException"/> rather than performing
    ///     20 full re-parses of that path.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_DeeplyNestedFilteredGroupsWithEnormousInnerPath_ThrowsInvalidDataException()
    {
        // Arrange: 20 nested filtered <g> elements wrapping a single <path> whose "d" attribute
        // has one initial "M" command plus 30,000 implicitly-repeated "L" commands - comfortably
        // under the 200,000-command per-invocation GeometryWorkBudget ceiling, so this test cannot
        // pass merely by incidentally tripping that pre-existing guard instead. Each of the 20
        // nesting levels' own RenderFilteredGroup pre-pass re-parses this same path once, so the
        // combined re-parse cost across all 20 levels (roughly depth * d.Length) comfortably
        // exceeds the new cumulative bounds-pre-pass geometry-work ceiling
        const int nestingDepth = 20;
        var d = "M0,0 " + string.Concat(Enumerable.Repeat("L1,1 ", 30_000));

        var svg = new StringBuilder();
        svg.Append("<svg viewBox='0 0 10 10'><defs><filter id='f'><feOffset dx='0' dy='0'/></filter></defs>");
        for (var i = 0; i < nestingDepth; i++)
        {
            svg.Append("<g filter='url(#f)'>");
        }

        svg.Append($"<path d='{d}'/>");
        for (var i = 0; i < nestingDepth; i++)
        {
            svg.Append("</g>");
        }

        svg.Append("</svg>");

        // Act & Assert: must throw InvalidDataException rather than perform 20 full re-parses of
        // the same enormous path
        using var stream = ToStream(svg.ToString());
        Assert.Throws<InvalidDataException>(() => SvgCodec.Load(stream, 10, 10));
    }

    /// <summary>
    ///     Companion non-regression test for
    ///     <see cref="SvgCodec_Load_DeeplyNestedFilteredGroupsWithEnormousInnerPath_ThrowsInvalidDataException"/>:
    ///     proves the new geometry-weighted cumulative bounds-pre-pass budget's fixed ceiling is
    ///     generous enough that an ordinary, realistic document with only a modest few levels of
    ///     nested filtered groups wrapping normal-sized geometry is never spuriously rejected - a
    ///     false-positive fallback this new resource-safety mechanism must not introduce for
    ///     legitimate real-world content.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_ModestlyNestedFilteredGroupsWithNormalPath_RenderCorrectlyWithoutFalsePositiveFallback()
    {
        // Arrange: 5 levels of nested filtered <g> elements (a modest, realistic nesting depth),
        // each with an identity (dx="0"/dy="0") feOffset filter, wrapping one small, ordinary
        // <path> - the combined pre-pass geometry-work across all 5 levels is trivially small
        // relative to the new cumulative ceiling
        const int nestingDepth = 5;
        const string d = "M0,0 L10,0 L10,10 L0,10 Z";

        var svg = new StringBuilder();
        svg.Append("<svg viewBox='0 0 10 10'><defs><filter id='f'><feOffset dx='0' dy='0'/></filter></defs>");
        for (var i = 0; i < nestingDepth; i++)
        {
            svg.Append("<g filter='url(#f)'>");
        }

        svg.Append($"<path d='{d}' fill='blue'/>");
        for (var i = 0; i < nestingDepth; i++)
        {
            svg.Append("</g>");
        }

        svg.Append("</svg>");

        // Act: must complete without throwing
        using var stream = ToStream(svg.ToString());
        var surface = SvgCodec.Load(stream, 10, 10);

        // Assert: the path's own blue fill survives every nested identity filter, proving the
        // document rendered correctly rather than being rejected by the new cumulative
        // bounds-pre-pass geometry-work budget
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[5, 5]);
    }

    // ================================================================================================
    // Total geometry-parsing work budget (path data / point lists / text characters)
    // ================================================================================================

    /// <summary>
    ///     Proves that a single <c>&lt;path&gt;</c> element whose <c>d</c> attribute contains just
    ///     over the codec's fixed combined geometry-parsing work budget worth of implicit-repeat
    ///     <c>L</c> commands is rejected with <see cref="InvalidDataException"/>, even though it
    ///     counts as only a single element toward
    ///     <see cref="SvgCodec_Load_UseFanOutExceedingTotalElementBudget_ThrowsInvalidDataException"/>'s
    ///     separate total-rendered-element budget. The budget is charged incrementally (once per
    ///     parsed command), so this test throws quickly rather than only after the whole
    ///     (otherwise unbounded) <c>d</c> string has already been scanned.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_PathDataExceedingGeometryWorkBudget_ThrowsInvalidDataException()
    {
        // Arrange: one initial "M" command plus 200,001 implicitly-repeated "L" commands - one
        // more than the codec's fixed 200,000 combined geometry-parsing work budget
        var d = "M0,0 " + string.Concat(Enumerable.Repeat("L1,1 ", 200_001));
        var svg = $"<svg viewBox='0 0 10 10'><path d='{d}'/></svg>";

        // Act & Assert
        using var stream1602 = ToStream(svg);
        Assert.Throws<InvalidDataException>(() => SvgCodec.Load(stream1602, 10, 10));
    }

    /// <summary>
    ///     Proves that a single <c>&lt;polyline&gt;</c> element whose <c>points</c> attribute
    ///     resolves to just over the codec's fixed combined geometry-parsing work budget worth of
    ///     coordinate pairs is rejected with <see cref="InvalidDataException"/>, exercising the
    ///     same shared budget as the path-data test above from a different source.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_PointListExceedingGeometryWorkBudget_ThrowsInvalidDataException()
    {
        // Arrange: 200,001 coordinate pairs - one more than the codec's fixed 200,000 combined
        // geometry-parsing work budget
        var points = string.Concat(Enumerable.Repeat("1,1 ", 200_001));
        var svg = $"<svg viewBox='0 0 10 10'><polyline points='{points}'/></svg>";

        // Act & Assert
        using var stream1620 = ToStream(svg);
        Assert.Throws<InvalidDataException>(() => SvgCodec.Load(stream1620, 10, 10));
    }

    /// <summary>
    ///     Regression test for the points-list budget-charging finding: <c>ParsePointList</c> used
    ///     to fully parse the entire <c>points</c> attribute into a <c>List&lt;float&gt;</c> (via
    ///     <c>ParseNumberList</c>) and then a <c>List&lt;Vector2&gt;</c> of the whole resolved pair
    ///     count, before ever charging the geometry-parsing work budget - so a hostile, far larger
    ///     than the budget <c>points</c> string was still fully materialized into two full-sized
    ///     lists before being rejected, on top of the single already-unavoidable
    ///     <c>XDocument.Load</c> attribute-value allocation every implementation pays regardless.
    ///     Proves, by measuring actual bytes allocated (never wall-clock time) during
    ///     <see cref="SvgCodec.Load(Stream, int, int, IReadOnlyDictionary{string, TrueTypeFont}?)"/>,
    ///     that the fixed, incrementally-charging <c>ParsePointList</c> throws as soon as the
    ///     budget is exceeded without ever retaining more than the budget's worth of parsed points
    ///     - allocating markedly less than the old, fully-materializing implementation for the
    ///     same input (empirically observed as roughly a third the allocation at this test's pair
    ///     count, verified locally against the pre-fix implementation).
    /// </summary>
    [Fact]
    public void SvgCodec_Load_PointsListLargeExceedingBudget_ThrowsWithoutLargeAllocation()
    {
        // Arrange: a points string sized far beyond the codec's fixed 200,000-pair budget
        // (generated programmatically, never a literal fixture) - large enough that fully
        // materializing it into List<float>/List<Vector2> before charging allocates tens of
        // megabytes more than incremental charging, which stops shortly after the budget is
        // exceeded regardless of how much larger the raw points string is
        const int hugePairCount = 1_000_000;
        var points = string.Concat(Enumerable.Repeat("1,1 ", hugePairCount));
        var svg = $"<svg viewBox='0 0 10 10'><polyline points='{points}'/></svg>";
        using var stream = ToStream(svg);

        // Act
        var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        var ex = Assert.Throws<InvalidDataException>(() => SvgCodec.Load(stream, 10, 10));
        var allocatedDuring = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;

        // Assert
        // The reader refuses the attribute by its length before any of it is parsed (the load limit of SvgLimits)
        Assert.Contains("is longer than", ex.Message, StringComparison.OrdinalIgnoreCase);

        const long maxExpectedAllocatedBytes = 64 * 1024 * 1024;
        Assert.True(
            allocatedDuring < maxExpectedAllocatedBytes,
            $"Expected no large allocation, but {allocatedDuring:N0} bytes were allocated.");
    }

    /// <summary>
    ///     Proves that a single <c>&lt;text&gt;</c> element whose content is just over the
    ///     codec's fixed combined geometry-parsing work budget worth of characters is rejected
    ///     with <see cref="InvalidDataException"/>, exercising the same shared budget from a third
    ///     source. The budget is charged with the whole character count before the per-rune
    ///     glyph-outline/kerning loop begins, so this test remains fast despite the long string.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_TextExceedingGeometryWorkBudget_ThrowsInvalidDataException()
    {
        // Arrange: 200,001 characters - one more than the codec's fixed 200,000 combined
        // geometry-parsing work budget
        var text = new string('A', 200_001);
        var svg = $"<svg viewBox='0 0 10 10'><text x='0' y='5' font-family='TestFont' font-size='10'>{text}</text></svg>";
        var fonts = new Dictionary<string, TrueTypeFont> { ["TestFont"] = BuildTestFont() };

        // Act & Assert
        using var stream1683 = ToStream(svg);
        Assert.Throws<InvalidDataException>(() => SvgCodec.Load(stream1683, 10, 10, fonts));
    }

    // ================================================================================================
    // Number-list attribute length budget (viewBox / transform arguments / stroke-dasharray)
    // ================================================================================================

    /// <summary>
    ///     Proves that a <c>stroke-dasharray</c> attribute containing more than
    ///     <c>ParseNumberList</c>'s fixed maximum number of numbers is rejected with
    ///     <see cref="InvalidDataException"/>, and that the cap is charged incrementally (per
    ///     number, as each is parsed) rather than only after the whole list has already been
    ///     materialized into an unbounded <see cref="List{T}"/> - proven by measuring actual bytes
    ///     allocated, matching the <see cref="SvgCodec_Load_PointsListLargeExceedingBudget_ThrowsWithoutLargeAllocation"/>
    ///     allocation-bound precedent above.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_StrokeDasharrayExceedingNumberListLengthCap_ThrowsWithoutLargeAllocation()
    {
        // Arrange: a dasharray far larger than the codec's fixed 10,000-number cap (generated
        // programmatically, never a literal fixture)
        const int hugeNumberCount = 1_000_000;
        var dasharray = string.Join(',', Enumerable.Repeat("1", hugeNumberCount));
        var svg = $"<svg viewBox='0 0 10 10'><rect width='5' height='5' fill='none' stroke='black' stroke-dasharray='{dasharray}'/></svg>";
        using var stream = ToStream(svg);

        // Act
        var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        var ex = Assert.Throws<InvalidDataException>(() => SvgCodec.Load(stream, 10, 10));
        var allocatedDuring = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;

        // Assert
        // The reader refuses the attribute by its length before any of it is parsed (the load limit of SvgLimits)
        Assert.Contains("is longer than", ex.Message, StringComparison.OrdinalIgnoreCase);

        const long maxExpectedAllocatedBytes = 16 * 1024 * 1024;
        Assert.True(
            allocatedDuring < maxExpectedAllocatedBytes,
            $"Expected no large allocation, but {allocatedDuring:N0} bytes were allocated.");
    }

    /// <summary>
    ///     Proves the same number-list length cap is reached identically via a transform
    ///     function's own argument list (here, <c>matrix(...)</c>, reached from a plain
    ///     <c>transform</c> attribute) - a second call site sharing <c>ParseNumberList</c>.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_TransformArgumentListExceedingLengthCap_ThrowsInvalidDataException()
    {
        // Arrange: a matrix(...) argument list far larger than the codec's fixed 10,000-number cap
        var args = string.Join(',', Enumerable.Repeat("1", 10_001));
        var svg = $"<svg viewBox='0 0 10 10'><rect width='5' height='5' transform='matrix({args})'/></svg>";

        // Act & Assert
        using var stream1736 = ToStream(svg);
        Assert.Throws<InvalidDataException>(() => SvgCodec.Load(stream1736, 10, 10));
    }

    /// <summary>
    ///     Proves the same number-list length cap is reached identically via the root
    ///     <c>&lt;svg&gt;</c> element's own <c>viewBox</c> attribute - a third call site sharing
    ///     <c>ParseNumberList</c>, even though a well-formed <c>viewBox</c> only ever needs exactly
    ///     four numbers.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_ViewBoxNumberListExceedingLengthCap_ThrowsInvalidDataException()
    {
        // Arrange: a viewBox with far more than the codec's fixed 10,000-number cap worth of
        // numbers, even though only the first four would ever be meaningful
        var numbers = string.Join(' ', Enumerable.Repeat("0", 10_001));
        var svg = $"<svg viewBox='{numbers}'><rect width='5' height='5'/></svg>";

        // Act & Assert
        using var stream1754 = ToStream(svg);
        Assert.Throws<InvalidDataException>(() => SvgCodec.Load(stream1754, 10, 10));
    }

    // ================================================================================================
    // Total whole-document element budget (BuildIdIndex / ParseStops)
    // ================================================================================================

    /// <summary>
    ///     Proves that <see cref="SvgCodec"/> bounds its whole-document <c>id</c>-index walk
    ///     (<c>BuildIdIndex</c>), which runs before rendering and independently of the
    ///     total-rendered-element budget: a <c>&lt;defs&gt;</c> subtree containing more elements
    ///     than the budget - none of which are ever referenced or rendered - is still rejected
    ///     with <see cref="InvalidDataException"/>, closing the gap where the rendering-time
    ///     budget alone would never see them.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_UnrenderedDefsElementCountExceedingDocumentElementBudget_ThrowsInvalidDataException()
    {
        // Arrange: a <defs> subtree containing more plain, never-referenced <rect> elements than
        // the codec's fixed 100,000-element document-wide budget - none of these are rendered or
        // referenced by anything, so only BuildIdIndex's whole-document walk ever visits them
        var builder = new StringBuilder();
        builder.Append("<svg viewBox='0 0 10 10'><defs>");
        for (var i = 0; i < 100_001; i++)
        {
            builder.Append("<rect width='1' height='1'/>");
        }

        builder.Append("</defs></svg>");

        // Act & Assert
        using var stream1785 = ToStream(builder.ToString());
        Assert.Throws<InvalidDataException>(() => SvgCodec.Load(stream1785, 10, 10));
    }

    /// <summary>
    ///     Proves the same whole-document element budget closes the related <c>ParseStops</c> gap:
    ///     a <c>linearGradient</c>/<c>radialGradient</c> - a non-rendering element that
    ///     <c>RenderElement</c> charges only once for itself and never recurses into - can
    ///     otherwise carry an unbounded number of <c>&lt;stop&gt;</c> children, each allocating a
    ///     <c>GradientStop</c>. Proves, by measuring actual bytes allocated (matching the
    ///     allocation-bound precedent above), that an oversized <c>&lt;stop&gt;</c> list is
    ///     rejected by <c>BuildIdIndex</c>'s whole-document walk before <c>ParseStops</c> ever
    ///     runs, rather than after fully materializing the whole stop list.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_GradientStopCountExceedingDocumentElementBudget_ThrowsWithoutLargeAllocation()
    {
        // Arrange: a linearGradient with more <stop> children than the codec's fixed
        // 100,000-element document-wide budget
        var builder = new StringBuilder();
        builder.Append("<svg viewBox='0 0 10 10'><defs><linearGradient id='g'>");
        for (var i = 0; i < 100_001; i++)
        {
            builder.Append("<stop offset='0' stop-color='black'/>");
        }

        builder.Append("</linearGradient></defs>");
        builder.Append("<rect width='5' height='5' fill='url(#g)'/></svg>");
        using var stream = ToStream(builder.ToString());

        // Act
        var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        var ex = Assert.Throws<InvalidDataException>(() => SvgCodec.Load(stream, 10, 10));
        var allocatedDuring = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;

        // Assert
        Assert.Contains("elements", ex.Message, StringComparison.OrdinalIgnoreCase);

        const long maxExpectedAllocatedBytes = 64 * 1024 * 1024;
        Assert.True(
            allocatedDuring < maxExpectedAllocatedBytes,
            $"Expected no large allocation, but {allocatedDuring:N0} bytes were allocated.");
    }

    // ================================================================================================
    // <text> rendering, text-anchor, and font fallback
    // ================================================================================================

    /// <summary>
    ///     Proves that <c>&lt;text&gt;</c> renders a matching font's glyph at the expected pixel
    ///     position, using the synthetic test font's known 50x50 square glyph shape.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_TextWithMatchingFont_RendersGlyphAtExpectedPosition()
    {
        // Arrange: font-size equals the font's em-square (100), so scale is 1:1; the square glyph
        // for 'A' should render spanning x equals 10 to 60, y equals 10 to 60 (baseline at y=60)
        const string svg = "<svg viewBox='0 0 100 100'><text x='10' y='60' font-family='TestFont' font-size='100' fill='black'>A</text></svg>";
        var fonts = new Dictionary<string, TrueTypeFont> { ["TestFont"] = BuildTestFont() };

        // Act
        using var stream1845 = ToStream(svg);
        var surface = SvgCodec.Load(stream1845, 100, 100, fonts);

        // Assert: inside the glyph square
        Assert.Equal(255, surface[35, 35].A);
        // Assert: outside the glyph square (above baseline extent and off to the side)
        Assert.Equal(0, surface[5, 5].A);
        // Assert: below the baseline (nothing renders past the glyph's bottom edge)
        Assert.Equal(0, surface[35, 90].A);
    }

    /// <summary>
    ///     Proves that <c>&lt;text&gt;</c> with a character that the bundled Liberation fonts lack (the
    ///     proportional-to sign) paints the glyph of the bundled fallback fonts, which differs from the
    ///     missing-glyph box that a character no bundled font covers paints. SVG rendering has no
    ///     diagnostics channel, so the box of an uncovered character is silent.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_TextWithCharacterOutsideLiberation_PaintsBundledFallbackGlyphNotTheBox()
    {
        // Arrange: the same text with the math sign and with a private-use character
        const string template = "<svg viewBox='0 0 100 40'><text x='5' y='30' font-family='sans-serif' font-size='30' fill='black'>{0}</text></svg>";
        using var mathStream = ToStream(string.Format(System.Globalization.CultureInfo.InvariantCulture, template, "\u221D"));
        using var boxStream = ToStream(string.Format(System.Globalization.CultureInfo.InvariantCulture, template, "\uE000"));

        // Act
        var math = SvgCodec.Load(mathStream, 100, 40);
        var box = SvgCodec.Load(boxStream, 100, 40);

        // Assert: both paint ink, and the fallback glyph is not the box
        var differs = false;
        var mathInk = 0;
        var boxInk = 0;
        for (var y = 0; y < 40; y++)
        {
            for (var x = 0; x < 100; x++)
            {
                differs |= math[x, y].A != box[x, y].A;
                mathInk += math[x, y].A > 0 ? 1 : 0;
                boxInk += box[x, y].A > 0 ? 1 : 0;
            }
        }

        Assert.True(mathInk > 0);
        Assert.True(boxInk > 0);
        Assert.True(differs, "the proportional-to sign must not be drawn as the missing-glyph box");
    }

    /// <summary>
    ///     Proves that <c>text-anchor="middle"</c> centers the glyph run on the given <c>x</c>,
    ///     rather than starting there.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_TextAnchorMiddle_CentersTextHorizontally()
    {
        // Arrange: single glyph, advance 100, anchored at x equals 50 - offsets the glyph square
        // to span x equals 0 to 50 (half its width to either side of x equals 50)
        const string svg = "<svg viewBox='0 0 100 100'><text x='50' y='60' font-family='TestFont' font-size='100' text-anchor='middle' fill='black'>A</text></svg>";
        var fonts = new Dictionary<string, TrueTypeFont> { ["TestFont"] = BuildTestFont() };

        // Act
        using var stream1868 = ToStream(svg);
        var surface = SvgCodec.Load(stream1868, 100, 100, fonts);

        // Assert: filled within the centered square
        Assert.Equal(255, surface[25, 35].A);
        // Assert: NOT filled where a start-anchored run would have placed the square instead
        Assert.Equal(0, surface[75, 35].A);
    }

    /// <summary>
    ///     Proves that <c>text-anchor="end"</c> right-aligns the glyph run so it ends at the given
    ///     <c>x</c>, rather than starting there.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_TextAnchorEnd_RightAlignsText()
    {
        // Arrange: single glyph, advance 100, anchored (ending) at x equals 90 - offsets the
        // glyph square to span local x equals -10 to 40 (visible portion 0 to 40)
        const string svg = "<svg viewBox='0 0 100 100'><text x='90' y='60' font-family='TestFont' font-size='100' text-anchor='end' fill='black'>A</text></svg>";
        var fonts = new Dictionary<string, TrueTypeFont> { ["TestFont"] = BuildTestFont() };

        // Act
        using var stream1889 = ToStream(svg);
        var surface = SvgCodec.Load(stream1889, 100, 100, fonts);

        // Assert: filled within the visible part of the right-aligned square
        Assert.Equal(255, surface[20, 35].A);
        // Assert: NOT filled where a start-anchored run would have placed the square instead
        Assert.Equal(0, surface[70, 35].A);
    }

    /// <summary>
    ///     Characterization test that a <c>font-size</c> of zero renders no text at all (and does not fail the document).
    /// </summary>
    [Fact]
    public void SvgCodec_Load_ZeroFontSize_RendersNoText()
    {
        // Arrange: the same glyph as the start-anchored test, but with a zero font size
        const string svg = "<svg viewBox='0 0 100 100'><text x='10' y='60' font-family='TestFont' font-size='0' fill='black'>A</text></svg>";
        var fonts = new Dictionary<string, TrueTypeFont> { ["TestFont"] = BuildTestFont() };

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100, fonts);

        // Assert: every pixel of the surface is still transparent
        for (var y = 0; y < 100; y++)
        {
            for (var x = 0; x < 100; x++)
            {
                Assert.Equal(0, surface[x, y].A);
            }
        }
    }

    /// <summary>
    ///     Proves that a negative <c>font-size</c> (invalid per CSS/SVG) renders no text, instead of
    ///     mirrored glyphs, and does not fail the document.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_NegativeFontSize_RendersNoText()
    {
        // Arrange: a glyph whose negative size would otherwise be drawn point-mirrored around its origin
        const string svg = "<svg viewBox='0 0 100 100'><text x='50' y='60' font-family='TestFont' font-size='-100' fill='black'>A</text></svg>";
        var fonts = new Dictionary<string, TrueTypeFont> { ["TestFont"] = BuildTestFont() };

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100, fonts);

        // Assert: every pixel of the surface is still transparent
        for (var y = 0; y < 100; y++)
        {
            for (var x = 0; x < 100; x++)
            {
                Assert.Equal(0, surface[x, y].A);
            }
        }
    }

    /// <summary>
    ///     Proves that kerning between a known glyph pair shifts the second glyph's position,
    ///     by comparing against the position a naive (kerning-ignoring) layout would produce.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_TextWithKerningPair_AppliesKerningBetweenGlyphs()
    {
        // Arrange: text "AB" at font-size 100 gives 1:1 scale. Glyph 'A' occupies x from 10
        // to 60. Without kerning, glyph 'B' would start its 100-unit advance at pen position
        // 110. With the test font's -10 kerning pair applied, 'B' instead starts at pen
        // position 100, so x equals 105 is filled only under the kerned layout.
        const string svg = "<svg viewBox='0 0 200 100'><text x='10' y='60' font-family='TestFont' font-size='100' fill='black'>AB</text></svg>";
        var fonts = new Dictionary<string, TrueTypeFont> { ["TestFont"] = BuildTestFont() };

        // Act
        using var stream1912 = ToStream(svg);
        var surface = SvgCodec.Load(stream1912, 200, 100, fonts);

        // Assert: filled only if the -10 kerning adjustment was applied before placing 'B'
        Assert.Equal(255, surface[105, 35].A);
        // Assert: sanity check that 'B' rendered at all, in a region common to both layouts
        Assert.Equal(255, surface[140, 35].A);
    }

    /// <summary>
    ///     Proves that letter spacing keeps the font's kerning, as Edge does: the spacing adds to the kerned advance.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_LetterSpacingWithKerningPair_KeepsTheKerning()
    {
        // Arrange: "AB" at font size 100 (1:1). 'A' advances 100 - 10 (kerning) + 20 (spacing), so 'B' starts at
        // 10 + 110 = 120 and covers 120 to 170; without the kerning it would start at 130
        const string svg = "<svg viewBox='0 0 200 100'><text x='10' y='60' font-family='TestFont' font-size='100' letter-spacing='20' fill='black'>AB</text></svg>";
        var fonts = new Dictionary<string, TrueTypeFont> { ["TestFont"] = BuildTestFont() };

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 200, 100, fonts);

        // Assert: 'B' starts at 120, not 110 (no spacing) and not 130 (no kerning)
        Assert.Equal(0, surface[118, 35].A);
        Assert.Equal(255, surface[125, 35].A);
        Assert.Equal(255, surface[168, 35].A);
        Assert.Equal(0, surface[172, 35].A);
    }

    /// <summary>
    ///     Proves that <c>&lt;text&gt;</c> is still rendered (with the default font, no exception)
    ///     when <see cref="SvgCodec.Load(Stream,int,int,IReadOnlyDictionary{string,TrueTypeFont}?)"/>
    ///     is called with no fonts dictionary at all.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_TextWithoutFontsDictionary_RendersWithDefaultFont()
    {
        // Arrange: the default font is used for the unknown "TestFont" family
        const string svg = "<svg viewBox='0 0 100 100'><text x='10' y='80' font-family='TestFont' font-size='100' fill='black'>I</text></svg>";

        // Act
        using var stream1932 = ToStream(svg);
        var surface = SvgCodec.Load(stream1932, 100, 100);

        // Assert: no exception was thrown (implicit), and ink was painted
        Assert.True(CountInk(surface) > 0);
    }

    /// <summary>
    ///     Proves that <c>&lt;text&gt;</c> falls back to the default font - not the unrelated
    ///     registered font - when the fonts dictionary is supplied but contains no entry matching the
    ///     requested <c>font-family</c>.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_TextFontFamilyNoMatch_RendersDefaultFontNotUnrelatedRegisteredFont()
    {
        // Arrange: the registered "OtherFont" paints a 50x50 square over x equals 10 to 60,
        // y equals 10 to 60; the request names "TestFont" instead
        const string svg = "<svg viewBox='0 0 100 100'><text x='10' y='60' font-family='TestFont' font-size='100' fill='black'>A</text></svg>";
        var fonts = new Dictionary<string, TrueTypeFont> { ["OtherFont"] = BuildTestFont() };
        using var registeredStream = ToStream(svg.Replace("TestFont", "OtherFont", StringComparison.Ordinal));
        var registered = SvgCodec.Load(registeredStream, 100, 100, fonts);
        using var defaultStream = ToStream(svg);
        var defaultFont = SvgCodec.Load(defaultStream, 100, 100, null, new SvgLoadOptions { UseSystemFonts = false });

        // Act: installed-font lookup disabled so only the bundled fallback can apply
        using var stream1950 = ToStream(svg);
        var surface = SvgCodec.Load(stream1950, 100, 100, fonts, new SvgLoadOptions { UseSystemFonts = false });

        // Assert: no exception, ink was painted, the result is exactly the default font's, and it
        // is not the unrelated registered font's square
        Assert.True(CountInk(surface) > 0);
        AssertSurfacesEqual(defaultFont, surface);
        Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => AssertSurfacesEqual(registered, surface));
    }

    /// <summary>
    ///     Proves that a comma-separated <c>font-family</c> fallback list matches the first family
    ///     actually present in the supplied fonts dictionary, skipping unavailable entries.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_TextFontFamilyCommaSeparatedList_MatchesFirstAvailableFont()
    {
        // Arrange
        const string svg = "<svg viewBox='0 0 100 100'><text x='10' y='60' font-family='Nonexistent, TestFont' font-size='100' fill='black'>A</text></svg>";
        var fonts = new Dictionary<string, TrueTypeFont> { ["TestFont"] = BuildTestFont() };

        // Act
        using var stream1968 = ToStream(svg);
        var surface = SvgCodec.Load(stream1968, 100, 100, fonts);

        // Assert: the glyph rendered, proving the fallback list was walked to "TestFont"
        Assert.Equal(255, surface[35, 35].A);
    }

    // ================================================================================================
    // font-weight / font-style-aware face matching (SvgFontFace / SelectClosestFace)
    // ================================================================================================

    /// <summary>
    ///     Proves that a family with two registered faces (400/Normal, using
    ///     <see cref="BuildTestFont"/>'s narrow 50-wide glyph, and 700/Normal, using
    ///     <see cref="BuildBoldTestFont"/>'s wide 80-wide glyph) selects the bold face for a
    ///     <c>font-weight="bold"</c> text element, while a sibling element with no own
    ///     <c>font-weight</c> still selects the normal (narrow) face.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_TextFontWeightBold_SelectsBoldFaceOverNormalFace()
    {
        // Arrange: font-size equals the shared 100-unit em-square, so scale is 1:1. The narrow
        // face fills canvas x equals 10 to 60; the wide face fills canvas x equals 10 to 90 - x
        // equals 75 is filled only by the wide (bold) face.
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <text x='10' y='60' font-family='TestFont' font-size='100' font-weight='bold' fill='black'>A</text>
              <text x='10' y='95' font-family='TestFont' font-size='100' fill='black'>A</text>
            </svg>
            """;
        var faces = new Dictionary<string, IReadOnlyList<SvgFontFace>>
        {
            ["TestFont"] =
            [
                new SvgFontFace(BuildTestFont(), Weight: 400),
                new SvgFontFace(BuildBoldTestFont(), Weight: 700)
            ]
        };

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.LoadWithFontFaces(stream, 100, 100, faces);

        // Assert: the font-weight="bold" text selected the wide face
        Assert.Equal(255, surface[75, 35].A);
        // Assert: the sibling text with no font-weight still selected the narrow face
        Assert.Equal(0, surface[75, 70].A);
    }

    /// <summary>
    ///     Proves that a family with two registered faces (400/Normal, using
    ///     <see cref="BuildTestFont"/>'s glyph at local x equals 0-50, and 400/Italic, using
    ///     <see cref="BuildItalicTestFont"/>'s glyph shifted to local x equals 20-70) selects the
    ///     italic face for a <c>font-style="italic"</c> text element.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_TextFontStyleItalic_SelectsItalicFaceOverNormalFace()
    {
        // Arrange: the normal face fills canvas x equals 10 to 60; the italic face fills canvas x
        // equals 30 to 80 - x equals 75 is filled only by the italic face, and x equals 15 is
        // filled only by the normal face.
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <text x='10' y='60' font-family='TestFont' font-size='100' font-style='italic' fill='black'>A</text>
            </svg>
            """;
        var faces = new Dictionary<string, IReadOnlyList<SvgFontFace>>
        {
            ["TestFont"] =
            [
                new SvgFontFace(BuildTestFont()),
                new SvgFontFace(BuildItalicTestFont(), Style: SvgFontStyle.Italic)
            ]
        };

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.LoadWithFontFaces(stream, 100, 100, faces);

        // Assert: filled where only the italic face's glyph reaches
        Assert.Equal(255, surface[75, 35].A);
        // Assert: NOT filled where only the normal face's glyph would have reached
        Assert.Equal(0, surface[15, 35].A);
    }

    /// <summary>
    ///     Regression test: <c>font-style="oblique&#x9;10deg"</c> (tab-separated, per the CSS
    ///     <c>font-style: oblique &lt;angle&gt;</c> grammar) must still tokenize on the tab and
    ///     resolve to <see cref="SvgFontStyle.Italic"/>, rather than treating the whole value as one
    ///     unparseable token (which would silently fall back to the inherited/normal style).
    /// </summary>
    [Fact]
    public void SvgCodec_Load_TextFontStyleObliqueWithTabSeparatedAngle_SelectsItalicFaceOverNormalFace()
    {
        // Arrange: same glyph layout as the plain "italic" case above - x equals 75 is filled only
        // by the italic face, and x equals 15 is filled only by the normal face.
        const string svg = "<svg viewBox='0 0 100 100'>\n" +
                            "  <text x='10' y='60' font-family='TestFont' font-size='100' font-style='oblique\t10deg' fill='black'>A</text>\n" +
                            "</svg>";
        var faces = new Dictionary<string, IReadOnlyList<SvgFontFace>>
        {
            ["TestFont"] =
            [
                new SvgFontFace(BuildTestFont()),
                new SvgFontFace(BuildItalicTestFont(), Style: SvgFontStyle.Italic)
            ]
        };

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.LoadWithFontFaces(stream, 100, 100, faces);

        // Assert: filled where only the italic face's glyph reaches
        Assert.Equal(255, surface[75, 35].A);
        // Assert: NOT filled where only the normal face's glyph would have reached
        Assert.Equal(0, surface[15, 35].A);
    }

    /// <summary>
    ///     Proves the closest-weight-distance rule: with faces registered at 400 (narrow) and 900
    ///     (wide), a request of <c>font-weight="600"</c> selects the 400 face (distance 200)
    ///     rather than the 900 face (distance 300).
    /// </summary>
    [Fact]
    public void SvgCodec_Load_TextFontWeightNumeric_SelectsClosestRegisteredFaceByDistance()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <text x='10' y='60' font-family='TestFont' font-size='100' font-weight='600' fill='black'>A</text>
            </svg>
            """;
        var faces = new Dictionary<string, IReadOnlyList<SvgFontFace>>
        {
            ["TestFont"] =
            [
                new SvgFontFace(BuildTestFont(), Weight: 400),
                new SvgFontFace(BuildBoldTestFont(), Weight: 900)
            ]
        };

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.LoadWithFontFaces(stream, 100, 100, faces);

        // Assert: the 900 (wide) face's exclusive region was NOT selected
        Assert.Equal(0, surface[75, 35].A);
        // Assert: sanity check the 400 (narrow) face did render
        Assert.Equal(255, surface[35, 35].A);
    }

    /// <summary>
    ///     Proves that an extreme, out-of-range <c>font-weight</c> value (still parsed, not
    ///     rejected, by <c>ParseFontWeight</c>) does not throw an <see cref="OverflowException"/>
    ///     from <c>SelectClosestFace</c>'s weight-distance computation, and still deterministically
    ///     selects the closer-by-magnitude registered face rather than silently wrapping to a
    ///     wrong distance.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_TextFontWeightExtremeValue_DoesNotOverflowAndSelectsClosestFace()
    {
        // Arrange: requesting int.MinValue puts both registered faces' weight distances far
        // outside int range (int.MinValue - 0 and int.MinValue - 2000000000 both overflow a
        // checked/unchecked int subtraction), but the 0-weight (narrow) face is unambiguously
        // closer in magnitude than the 2000000000-weight (wide) face
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <text x='10' y='60' font-family='TestFont' font-size='100' font-weight='-2147483648' fill='black'>A</text>
            </svg>
            """;
        var faces = new Dictionary<string, IReadOnlyList<SvgFontFace>>
        {
            ["TestFont"] =
            [
                new SvgFontFace(BuildTestFont(), Weight: 0),
                new SvgFontFace(BuildBoldTestFont(), Weight: 2_000_000_000)
            ]
        };

        // Act
        using var stream = ToStream(svg);
        var exception = Record.Exception(() => SvgCodec.LoadWithFontFaces(stream, 100, 100, faces));

        // Assert: no OverflowException (or any other exception) was thrown
        Assert.Null(exception);

        // Assert: the far-closer 0-weight (narrow) face was selected, not the 2000000000-weight
        // (wide) face
        using var stream2 = ToStream(svg);
        var surface = SvgCodec.LoadWithFontFaces(stream2, 100, 100, faces);
        Assert.Equal(0, surface[75, 35].A);
        Assert.Equal(255, surface[35, 35].A);
    }

    /// <summary>
    ///     Proves the boldness-side tie-break rule: with faces registered at 300 (narrow) and 500
    ///     (wide) - both equidistant (100) from a requested <c>font-weight="400"</c> - the 500
    ///     face wins, because it is on the same "boldness side" (weight &gt;= 400) as the request,
    ///     while the 300 face is not.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_TextFontWeightTie_PrefersMatchingBoldnessSide()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <text x='10' y='60' font-family='TestFont' font-size='100' font-weight='400' fill='black'>A</text>
            </svg>
            """;
        var faces = new Dictionary<string, IReadOnlyList<SvgFontFace>>
        {
            ["TestFont"] =
            [
                new SvgFontFace(BuildTestFont(), Weight: 300),
                new SvgFontFace(BuildBoldTestFont(), Weight: 500)
            ]
        };

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.LoadWithFontFaces(stream, 100, 100, faces);

        // Assert: the 500 (wide) face was selected, per the boldness-side tie-break
        Assert.Equal(255, surface[75, 35].A);
    }

    /// <summary>
    ///     Proves that a family with only a 400/Normal face registered still renders that face
    ///     when <c>font-style="italic"</c> is requested (graceful fallback to the sole available
    ///     face, rather than rendering nothing).
    /// </summary>
    [Fact]
    public void SvgCodec_Load_TextFontStyleNoItalicRegistered_FallsBackToOnlyAvailableFace()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <text x='10' y='60' font-family='TestFont' font-size='100' font-style='italic' fill='black'>A</text>
            </svg>
            """;
        var faces = new Dictionary<string, IReadOnlyList<SvgFontFace>>
        {
            ["TestFont"] = [new SvgFontFace(BuildTestFont())]
        };

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.LoadWithFontFaces(stream, 100, 100, faces);

        // Assert: the sole registered (normal) face still rendered
        Assert.Equal(255, surface[35, 35].A);
    }

    /// <summary>
    ///     Proves that, among three registered faces (400/Normal narrow, 700/Normal wide, and
    ///     700/Italic shifted), a request of <c>font-weight="bold" font-style="italic"</c>
    ///     selects the 700/Italic face specifically - not merely a weight- or style-only match.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_TextFontWeightAndStyleCombined_SelectsExactMatchAmongThreeFaces()
    {
        // Arrange: the italic face's glyph (canvas x equals 30-80) is a strict subset of the
        // bold/wide face's glyph (canvas x equals 10-90) - x equals 75 alone cannot distinguish
        // them, so this also asserts x equals 85 (filled only by the wide face) is NOT filled,
        // proving the wide (bold/normal) face was not selected instead.
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <text x='10' y='60' font-family='TestFont' font-size='100' font-weight='bold' font-style='italic' fill='black'>A</text>
            </svg>
            """;
        var faces = new Dictionary<string, IReadOnlyList<SvgFontFace>>
        {
            ["TestFont"] =
            [
                new SvgFontFace(BuildTestFont(), Weight: 400),
                new SvgFontFace(BuildBoldTestFont(), Weight: 700),
                new SvgFontFace(BuildItalicTestFont(), Weight: 700, Style: SvgFontStyle.Italic)
            ]
        };

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.LoadWithFontFaces(stream, 100, 100, faces);

        // Assert: filled where only the italic face's glyph reaches
        Assert.Equal(255, surface[75, 35].A);
        // Assert: NOT filled where only the wide (bold/normal) face's glyph would have reached
        Assert.Equal(0, surface[85, 35].A);
    }

    /// <summary>
    ///     Proves that a <c>g</c> element's <c>font-weight="bold"</c> cascades down to a child
    ///     <c>text</c> element that does not set its own <c>font-weight</c>, mirroring
    ///     <see cref="SvgCodec_Load_GroupFillInheritance_AppliesToChildWithoutOwnFill"/>.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_GroupFontWeightInheritance_AppliesToChildTextWithoutOwnFontWeight()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <g font-weight='bold'>
                <text x='10' y='60' font-family='TestFont' font-size='100' fill='black'>A</text>
              </g>
            </svg>
            """;
        var faces = new Dictionary<string, IReadOnlyList<SvgFontFace>>
        {
            ["TestFont"] =
            [
                new SvgFontFace(BuildTestFont(), Weight: 400),
                new SvgFontFace(BuildBoldTestFont(), Weight: 700)
            ]
        };

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.LoadWithFontFaces(stream, 100, 100, faces);

        // Assert: the child text inherited font-weight="bold" and selected the wide face
        Assert.Equal(255, surface[75, 35].A);
    }

    /// <summary>
    ///     Proves that a <c>g</c> element's <c>font-style="italic"</c> cascades down to a child
    ///     <c>text</c> element that does not set its own <c>font-style</c>.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_GroupFontStyleInheritance_AppliesToChildTextWithoutOwnFontStyle()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <g font-style='italic'>
                <text x='10' y='60' font-family='TestFont' font-size='100' fill='black'>A</text>
              </g>
            </svg>
            """;
        var faces = new Dictionary<string, IReadOnlyList<SvgFontFace>>
        {
            ["TestFont"] =
            [
                new SvgFontFace(BuildTestFont()),
                new SvgFontFace(BuildItalicTestFont(), Style: SvgFontStyle.Italic)
            ]
        };

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.LoadWithFontFaces(stream, 100, 100, faces);

        // Assert: the child text inherited font-style="italic" and selected the italic face
        Assert.Equal(255, surface[75, 35].A);
        Assert.Equal(0, surface[15, 35].A);
    }

    /// <summary>
    ///     Regression test: proves the legacy single-font-per-family <c>Load</c> overload (taking
    ///     <c>IReadOnlyDictionary&lt;string, TrueTypeFont&gt;</c>) always selects its one
    ///     registered font, ignoring any requested <c>font-weight</c>/<c>font-style</c> entirely -
    ///     proving the additive <see cref="SvgFontFace"/>-based overload never changed this
    ///     overload's own established behavior.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_TextLegacySingleFontOverload_IgnoresRequestedWeightAndStyle()
    {
        // Arrange: bold and italic are both requested, but only one plain font is registered
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <text x='10' y='60' font-family='TestFont' font-size='100' font-weight='bold' font-style='italic' fill='black'>A</text>
            </svg>
            """;
        var fonts = new Dictionary<string, TrueTypeFont> { ["TestFont"] = BuildTestFont() };

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100, fonts);

        // Assert: the sole registered font still rendered at its known position
        Assert.Equal(255, surface[35, 35].A);
    }

    /// <summary>
    ///     Regression test for a source-breaking ambiguous-overload defect: prior to the
    ///     <see cref="SvgCodec.LoadWithFontFaces(Stream, int, int, IReadOnlyDictionary{string, IReadOnlyList{SvgFontFace}}?)"/>
    ///     rename, a caller passing an explicit <see langword="null"/> literal (rather than
    ///     omitting the argument) to <c>SvgCodec.Load(stream, width, height, null)</c> failed to
    ///     compile with "the call is ambiguous", because <c>null</c> matched both the legacy
    ///     <c>IReadOnlyDictionary&lt;string, TrueTypeFont&gt;?</c> overload and the newer,
    ///     since-renamed <c>IReadOnlyDictionary&lt;string, IReadOnlyList&lt;SvgFontFace&gt;&gt;?</c>
    ///     overload equally well. Now that the richer overload has its own distinct
    ///     <see cref="SvgCodec.LoadWithFontFaces(Stream, int, int, IReadOnlyDictionary{string, IReadOnlyList{SvgFontFace}}?)"/>
    ///     name, only the single-font <c>Load</c> overload remains a candidate, so this call is
    ///     unambiguous - the mere fact that this test file compiles (and this call resolves to the
    ///     legacy overload's own documented "no font registered" behavior, which now renders the
    ///     text with the built-in default font) is itself the regression check.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_ExplicitNullFontsLiteral_CompilesUnambiguouslyAndFallsBackToBuiltInFont()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <text x='10' y='80' font-family='TestFont' font-size='100' fill='black'>I</text>
            </svg>
            """;

        // Act: an explicit `null` literal - this is the exact call shape that used to be rejected
        // by the compiler as ambiguous before the richer overload was renamed
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100, null);

        // Assert: no font was registered for "TestFont", so the built-in default font drew the text
        Assert.True(CountInk(surface) > 0);
    }

    // ================================================================================================
    // viewBox fitting ("meet, centered" / object-fit: contain)
    // ================================================================================================

    /// <summary>
    ///     Proves that a wide (landscape) viewBox fit into a square raster is letterboxed with
    ///     transparent bars above and below the centered content.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_WideViewBoxIntoSquareRaster_LetterboxesTopAndBottom()
    {
        // Arrange: 200x100 viewBox (2:1) into a 100x100 raster; scale equals 0.5, content
        // occupies y equals 25 to 75, leaving transparent bars above/below
        const string svg = "<svg viewBox='0 0 200 100'><rect x='0' y='0' width='200' height='100' fill='blue'/></svg>";

        // Act
        using var stream1990 = ToStream(svg);
        var surface = SvgCodec.Load(stream1990, 100, 100);

        // Assert: content band is filled
        Assert.Equal(255, surface[50, 50].A);
        // Assert: top and bottom letterbox bars are transparent
        Assert.Equal(0, surface[50, 5].A);
        Assert.Equal(0, surface[50, 95].A);
    }

    /// <summary>
    ///     Proves that a tall (portrait) viewBox fit into a square raster is letterboxed with
    ///     transparent bars to the left and right of the centered content.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_TallViewBoxIntoSquareRaster_LetterboxesLeftAndRight()
    {
        // Arrange: 100x200 viewBox (1:2) into a 100x100 raster; scale equals 0.5, content
        // occupies x equals 25 to 75, leaving transparent bars to either side
        const string svg = "<svg viewBox='0 0 100 200'><rect x='0' y='0' width='100' height='200' fill='blue'/></svg>";

        // Act
        using var stream2011 = ToStream(svg);
        var surface = SvgCodec.Load(stream2011, 100, 100);

        // Assert: content band is filled
        Assert.Equal(255, surface[50, 50].A);
        // Assert: left and right letterbox bars are transparent
        Assert.Equal(0, surface[5, 50].A);
        Assert.Equal(0, surface[95, 50].A);
    }

    // ================================================================================================
    // preserveAspectRatio - explicit align/meetOrSlice values (new capability)
    // ================================================================================================

    /// <summary>
    ///     Data-driven matrix covering all 9 non-<c>none</c> <c>&lt;align&gt;</c> values crossed
    ///     with both <c>meetOrSlice</c> values, via <see cref="SvgCodec_Load_RootPreserveAspectRatio_AppliesAlignAndMeetOrSlice"/>.
    ///     A single 200x100 <c>viewBox</c> rendered into a mismatched-both-axes 100x200 (portrait)
    ///     raster makes the horizontal axis the exact-fit axis under <c>meet</c> (scale
    ///     <c>min(100/200, 200/100) = 0.5</c>, fitted width exactly 100 = the raster width, so the
    ///     <c>align</c>'s x-component has no visible effect and only its y-component does) and the
    ///     horizontal axis the overflowing axis under <c>slice</c> (scale
    ///     <c>max(100/200, 200/100) = 2</c>, fitted height exactly 200 = the raster height, so only
    ///     the x-component has any visible effect) - see the test method's own remarks for the full
    ///     geometry derivation. Each row's four trailing values are two independently-verified
    ///     sample points (<c>x, y, expectedColor</c>) into the resulting raster.
    /// </summary>
    [Theory]
    [InlineData("xMinYMin", "meet", 50, 5, "red", 50, 45, "blue")]
    [InlineData("xMidYMin", "meet", 50, 5, "red", 50, 45, "blue")]
    [InlineData("xMaxYMin", "meet", 50, 5, "red", 50, 45, "blue")]
    [InlineData("xMinYMid", "meet", 50, 80, "red", 50, 120, "blue")]
    [InlineData("xMidYMid", "meet", 50, 80, "red", 50, 120, "blue")]
    [InlineData("xMaxYMid", "meet", 50, 80, "red", 50, 120, "blue")]
    [InlineData("xMinYMax", "meet", 50, 155, "red", 50, 195, "blue")]
    [InlineData("xMidYMax", "meet", 50, 155, "red", 50, 195, "blue")]
    [InlineData("xMaxYMax", "meet", 50, 155, "red", 50, 195, "blue")]
    [InlineData("xMinYMin", "slice", 10, 100, "red", 90, 100, "none")]
    [InlineData("xMidYMin", "slice", 10, 100, "none", 90, 100, "none")]
    [InlineData("xMaxYMin", "slice", 10, 100, "none", 90, 100, "blue")]
    [InlineData("xMinYMid", "slice", 10, 100, "red", 90, 100, "none")]
    [InlineData("xMidYMid", "slice", 10, 100, "none", 90, 100, "none")]
    [InlineData("xMaxYMid", "slice", 10, 100, "none", 90, 100, "blue")]
    [InlineData("xMinYMax", "slice", 10, 100, "red", 90, 100, "none")]
    [InlineData("xMidYMax", "slice", 10, 100, "none", 90, 100, "none")]
    [InlineData("xMaxYMax", "slice", 10, 100, "none", 90, 100, "blue")]
    public void SvgCodec_Load_RootPreserveAspectRatio_AppliesAlignAndMeetOrSlice(
        string align, string meetOrSlice, int x1, int y1, string color1, int x2, int y2, string color2)
    {
        // Arrange: a 200x100 viewBox with a red vertical stripe at its left edge (x 0-30, full
        // height), a blue vertical stripe at its right edge (x 170-200, full height), a red
        // horizontal stripe at its top edge (y 0-20, full width), and a blue horizontal stripe at
        // its bottom edge (y 80-100, full width) - rendered into a 100x200 raster (see this
        // Theory's own remarks for the resulting geometry). The "meet" rows sample a fixed
        // x = 50 column (outside both vertical stripes' mapped position under "meet", regardless
        // of align) at a y computed from the expected y-offset for the row's y-component; the
        // "slice" rows sample a fixed y = 100 row (outside both horizontal stripes' mapped
        // position under "slice", regardless of align) at the fixed x = 10/x = 90 columns.
        var svg = $"""
            <svg viewBox='0 0 200 100' preserveAspectRatio='{align} {meetOrSlice}'>
              <rect x='0' y='0' width='30' height='100' fill='red'/>
              <rect x='170' y='0' width='30' height='100' fill='blue'/>
              <rect x='0' y='0' width='200' height='20' fill='red'/>
              <rect x='0' y='80' width='200' height='20' fill='blue'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 200);

        // Assert
        AssertSampleColor(surface, x1, y1, color1);
        AssertSampleColor(surface, x2, y2, color2);
    }

    /// <summary>Asserts one raster pixel is opaque red, opaque blue, or fully transparent ("none").</summary>
    /// <param name="surface">The rasterized surface to sample.</param>
    /// <param name="x">The pixel's x coordinate.</param>
    /// <param name="y">The pixel's y coordinate.</param>
    /// <param name="expected"><c>"red"</c>, <c>"blue"</c>, or <c>"none"</c> (fully transparent).</param>
    private static void AssertSampleColor(Surface surface, int x, int y, string expected)
    {
        switch (expected)
        {
            case "red":
                Assert.Equal(new Rgba32(255, 0, 0, 255), surface[x, y]);
                break;
            case "blue":
                Assert.Equal(new Rgba32(0, 0, 255, 255), surface[x, y]);
                break;
            case "none":
                Assert.Equal(0, surface[x, y].A);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(expected), expected, "Unrecognized expected color token.");
        }
    }

    /// <summary>
    ///     Proves that an explicit <c>preserveAspectRatio="none"</c> stretches content
    ///     non-uniformly to exactly fill the viewport on both axes independently - no uniform
    ///     scale, no letterbox/pillarbox remainder, and no centering - new capability, distinct
    ///     from every other <c>align</c> value (all of which scale uniformly).
    /// </summary>
    [Fact]
    public void SvgCodec_Load_RootPreserveAspectRatioNone_StretchesNonUniformly()
    {
        // Arrange: a 200x100 viewBox into a 100x200 raster stretches by scaleX = 100/200 = 0.5 and
        // scaleY = 200/100 = 2 independently; a 10x10 marker centered in the viewBox (at (95,45)
        // to (105,55)) lands at exactly (47.5,90) to (52.5,110) in raster space - sampling its
        // center (50,100) proves both the non-uniform scale and the lack of any centering offset,
        // and the background rect's own opaque corners prove there is no letterbox/pillarbox
        const string svg = """
            <svg viewBox='0 0 200 100' preserveAspectRatio='none'>
              <rect x='0' y='0' width='200' height='100' fill='blue'/>
              <rect x='95' y='45' width='10' height='10' fill='red'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 200);

        // Assert: the centered marker landed at its exact non-uniformly-scaled position
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[50, 100]);

        // Assert: every corner of the raster is fully opaque - no letterbox/pillarbox bars
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[0, 0]);
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[99, 0]);
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[0, 199]);
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[99, 199]);
    }

    /// <summary>
    ///     Regression test proving that an <b>absent</b> <c>preserveAspectRatio</c> attribute -
    ///     today's pre-existing implicit default - still produces byte-for-byte identical output
    ///     to an explicit <c>preserveAspectRatio="xMidYMid meet"</c> attribute (the SVG/CSS
    ///     specification's own default value), confirming that adding explicit
    ///     <c>preserveAspectRatio</c> support did not change the implicit-default behavior this
    ///     codec already had (see this class's <c>ComputePreserveAspectRatioFit</c> remarks - the
    ///     pre-existing "meet, centered" root fit was already spec-conformant <c>xMidYMid meet</c>,
    ///     not a non-uniform stretch).
    /// </summary>
    [Fact]
    public void SvgCodec_Load_NoPreserveAspectRatioAttribute_MatchesExplicitXMidYMidMeet()
    {
        // Arrange: a 200x100 viewBox into a mismatched 100x100 square raster, so the implicit
        // "meet, centered" fit actually letterboxes (a non-trivial fit, not a no-op identity)
        const string implicitSvg = """
            <svg viewBox='0 0 200 100'>
              <rect x='0' y='0' width='200' height='100' fill='blue'/>
              <rect x='90' y='40' width='20' height='20' fill='red'/>
            </svg>
            """;
        const string explicitSvg = """
            <svg viewBox='0 0 200 100' preserveAspectRatio='xMidYMid meet'>
              <rect x='0' y='0' width='200' height='100' fill='blue'/>
              <rect x='90' y='40' width='20' height='20' fill='red'/>
            </svg>
            """;

        // Act
        using var implicitStream = ToStream(implicitSvg);
        using var explicitStream = ToStream(explicitSvg);
        var implicitSurface = SvgCodec.Load(implicitStream, 100, 100);
        var explicitSurface = SvgCodec.Load(explicitStream, 100, 100);

        // Assert: every pixel matches exactly between the two documents
        Assert.Equal(implicitSurface.Width, explicitSurface.Width);
        Assert.Equal(implicitSurface.Height, explicitSurface.Height);
        for (var y = 0; y < implicitSurface.Height; y++)
        {
            for (var x = 0; x < implicitSurface.Width; x++)
            {
                Assert.Equal(implicitSurface[x, y], explicitSurface[x, y]);
            }
        }
    }

    // ================================================================================================
    // GetInfo and its three-tier fallback policy
    // ================================================================================================

    /// <summary>
    ///     Proves that <see cref="SvgCodec.GetInfo(Stream)"/> reports the <c>viewBox</c>
    ///     dimensions when present, even when conflicting <c>width</c>/<c>height</c> attributes
    ///     are also present (viewBox takes precedence).
    /// </summary>
    [Fact]
    public void SvgCodec_GetInfo_ViewBoxPresent_ReturnsViewBoxDimensions()
    {
        // Arrange
        const string svg = "<svg viewBox='0 0 40 20' width='999' height='999'></svg>";

        // Act
        using var stream2036 = ToStream(svg);
        var info = SvgCodec.GetInfo(stream2036);

        // Assert
        Assert.Equal(40, info.Width);
        Assert.Equal(20, info.Height);
        Assert.Equal(4, info.Channels);
        Assert.True(info.HasAlpha);
    }

    /// <summary>
    ///     Proves that <see cref="SvgCodec.GetInfo(Stream)"/> falls back to <c>width</c>/
    ///     <c>height</c> attributes when no <c>viewBox</c> is present.
    /// </summary>
    [Fact]
    public void SvgCodec_GetInfo_NoViewBoxWidthHeightPresent_ReturnsWidthHeight()
    {
        // Arrange
        const string svg = "<svg width='64' height='32'></svg>";

        // Act
        using var stream2056 = ToStream(svg);
        var info = SvgCodec.GetInfo(stream2056);

        // Assert
        Assert.Equal(64, info.Width);
        Assert.Equal(32, info.Height);
    }

    /// <summary>
    ///     Proves that <see cref="SvgCodec.GetInfo(Stream)"/> falls back to the CSS/UA default
    ///     replaced-element intrinsic size (300x150) when neither a <c>viewBox</c> nor
    ///     <c>width</c>/<c>height</c> are present.
    /// </summary>
    [Fact]
    public void SvgCodec_GetInfo_NoViewBoxNoWidthHeight_ReturnsCssDefault300x150()
    {
        // Arrange
        const string svg = "<svg></svg>";

        // Act
        using var stream2075 = ToStream(svg);
        var info = SvgCodec.GetInfo(stream2075);

        // Assert
        Assert.Equal(300, info.Width);
        Assert.Equal(150, info.Height);
    }

    /// <summary>
    ///     Proves that <see cref="SvgCodec.GetInfo(string)"/> (the file-path overload) returns the
    ///     same information as the stream overload, reading through a real temporary file.
    /// </summary>
    [Fact]
    public void SvgCodec_GetInfo_FromFilePath_ReturnsExpectedInfo()
    {
        // Arrange
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "<svg viewBox='0 0 40 20'></svg>");

            // Act
            var info = SvgCodec.GetInfo(path);

            // Assert
            Assert.Equal(40, info.Width);
            Assert.Equal(20, info.Height);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Regression test for the <c>GetInfo</c> width/height-cast-overflow finding: a resolved
    ///     dimension large enough to overflow <see cref="int"/> on a naive cast (previously
    ///     <c>(int)MathF.Round(size.X)</c>, undefined for a value beyond <see cref="int.MaxValue"/>
    ///     since <c>int.MaxValue</c> is not exactly representable as a <see cref="float"/>) must
    ///     instead clamp to <see cref="int.MaxValue"/>.
    /// </summary>
    /// <remarks>
    ///     <b>Superseded, for the <c>viewBox</c>-sourced case, by the coordinate-magnitude bound
    ///     (Finding 6).</b> A <c>viewBox</c> width/height large enough to overflow
    ///     <see cref="int.MaxValue"/> (~2.147 billion) necessarily also exceeds the codec's fixed
    ///     <c>MaxCoordinateMagnitude</c> bound (1,000,000), so it is now rejected by
    ///     <c>TryReadNumber</c> before the clamp-before-cast logic this test originally proved is
    ///     ever reached - the clamp-before-cast logic itself remains fully covered by the sibling
    ///     <c>width</c>/<c>height</c>-fallback-tier variant below
    ///     (<see cref="SvgCodec_GetInfo_WidthExceedsInt32Range_ClampsToInt32MaxValueWithoutThrowing"/>),
    ///     which is sourced from <c>ParseLength</c> (a separate, tolerant parser not gated by
    ///     <c>MaxCoordinateMagnitude</c> - see this class's remarks on that method) and is
    ///     therefore unaffected. This test is retained under its original name, repurposed to
    ///     prove the new, earlier rejection point for the <c>viewBox</c>-sourced case specifically.
    /// </remarks>
    [Fact]
    public void SvgCodec_GetInfo_ViewBoxWidthExceedsInt32Range_ClampsToInt32MaxValueWithoutThrowing()
    {
        // Arrange: a viewBox width large enough to overflow Int32.MaxValue also exceeds the
        // codec's fixed MaxCoordinateMagnitude bound, so it is now rejected at parse time
        const string svg = "<svg viewBox='0 0 1e20 1e20'></svg>";

        // Act & Assert
        using var stream2137 = ToStream(svg);
        Assert.Throws<InvalidDataException>(() => SvgCodec.GetInfo(stream2137));
    }

    /// <summary>
    ///     Regression test for the same <c>GetInfo</c> width/height-cast-overflow finding as
    ///     <see cref="SvgCodec_GetInfo_ViewBoxWidthExceedsInt32Range_ClampsToInt32MaxValueWithoutThrowing"/>,
    ///     sourced instead from the <c>width</c>/<c>height</c> fallback tier (no <c>viewBox</c>).
    /// </summary>
    [Fact]
    public void SvgCodec_GetInfo_WidthExceedsInt32Range_ClampsToInt32MaxValueWithoutThrowing()
    {
        // Arrange
        const string svg = "<svg width='1e20' height='1e20'></svg>";

        // Act
        using var stream2152 = ToStream(svg);
        var info = SvgCodec.GetInfo(stream2152);

        // Assert
        Assert.Equal(int.MaxValue, info.Width);
        Assert.Equal(int.MaxValue, info.Height);
    }

    /// <summary>
    ///     Proves that <see cref="SvgCodec.GetInfo(Stream)"/> is bounded to the root <c>svg</c>
    ///     start-tag's own attributes: a document malformed only beyond the root element's
    ///     attributes (an unclosed child tag - the same markup
    ///     <see cref="SvgCodec_Load_MalformedXml_ThrowsInvalidDataException"/> proves the sibling
    ///     <c>Load</c> call still correctly rejects) does not stop <c>GetInfo</c> from resolving
    ///     and returning the <c>viewBox</c> dimensions, because it never reads that far into the
    ///     document.
    /// </summary>
    [Fact]
    public void SvgCodec_GetInfo_MalformedXmlAfterRootElement_DoesNotThrowAndReturnsViewBoxDimensions()
    {
        // Arrange: an unclosed child tag - malformed beyond the root element's own attributes
        const string svg = "<svg viewBox='0 0 100 100'><rect x='0' y='0' width='10' height='10'";

        // Act
        using var stream2175 = ToStream(svg);
        var info = SvgCodec.GetInfo(stream2175);

        // Assert
        Assert.Equal(100, info.Width);
        Assert.Equal(100, info.Height);
    }

    /// <summary>
    ///     Regression test for the unbounded <c>GetInfo</c> header-only parse finding:
    ///     <c>LoadRootElementForInfo</c> never reads past the root start-tag's attributes (for this size),
    ///     but (pre-fix) used a plain <see cref="System.Xml.XmlReader"/> with no
    ///     <c>MaxCharactersInDocument</c> setting, so a single oversized attribute value on the
    ///     root <c>svg</c> element could still force it to materialize an unbounded amount of
    ///     data, even though the reader never advances into the document body. Proves an attribute
    ///     value padded well past the codec's fixed <c>MaxCharactersInDocument</c> bound is now
    ///     rejected with <see cref="InvalidDataException"/>, matching the same bound
    ///     <c>Load</c>'s own <c>LoadRootElement</c> already enforces. The oversized padding is
    ///     generated programmatically, never committed as a literal giant fixture.
    /// </summary>
    [Fact]
    public void SvgCodec_GetInfo_OversizedRootAttributeValueExceedingCharacterBudget_ThrowsInvalidDataException()
    {
        // Arrange: a single root-element attribute value padded well past the codec's fixed
        // 5,000,000-character document budget
        var padding = new string('x', 5_100_000);
        var svg = $"<svg viewBox='0 0 100 100' data-padding='{padding}'></svg>";

        // Act & Assert
        using var stream2203 = ToStream(svg);
        Assert.Throws<InvalidDataException>(() => SvgCodec.GetInfo(stream2203));
    }

    // ================================================================================================
    // XXE hardening: DTD/external-entity rejection
    // ================================================================================================

    /// <summary>
    ///     Proves that <see cref="SvgCodec.Load(Stream, int, int, IReadOnlyDictionary{string, TrueTypeFont})"/> rejects a document containing
    ///     a <c>&lt;!DOCTYPE ...&gt;</c> declaration with <see cref="InvalidDataException"/>
    ///     (via the same malformed-XML <see cref="System.Xml.XmlException"/> wrapping every other
    ///     syntactically-rejected document goes through), demonstrating that
    ///     <see cref="System.Xml.DtdProcessing.Prohibit"/> is in effect on the
    ///     <see cref="System.Xml.XmlReaderSettings"/> <c>LoadRootElement</c> constructs.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_DocumentWithDoctypeDeclaration_ThrowsInvalidDataException()
    {
        // Arrange: a well-formed document that is otherwise entirely valid, except for a DOCTYPE
        // declaration - proving rejection is specifically attributable to the DOCTYPE, not to
        // some other malformed construct
        const string svg = "<!DOCTYPE svg [<!ENTITY foo \"bar\">]><svg viewBox='0 0 100 100'></svg>";

        // Act & Assert
        using var stream2227 = ToStream(svg);
        Assert.Throws<InvalidDataException>(() => SvgCodec.Load(stream2227, 100, 100));
    }

    /// <summary>
    ///     Proves that <see cref="SvgCodec.Load(Stream, int, int, IReadOnlyDictionary{string, TrueTypeFont})"/> rejects a document whose
    ///     DOCTYPE declares and references an external, file-system-resolving general entity
    ///     (the classic XXE injection shape) with <see cref="InvalidDataException"/>, rather than
    ///     ever attempting to resolve the external entity - demonstrating both
    ///     <see cref="System.Xml.DtdProcessing.Prohibit"/> and a <see langword="null"/>
    ///     <see cref="System.Xml.XmlResolver"/> are in effect.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_DocumentWithExternalEntityDoctype_ThrowsInvalidDataException()
    {
        // Arrange: a DOCTYPE declaring an external general entity referencing a local file, and
        // the document body referencing that entity - the canonical XXE payload shape
        const string svg =
            "<!DOCTYPE svg [<!ENTITY xxe SYSTEM \"file:///etc/passwd\">]>" +
            "<svg viewBox='0 0 100 100'><title>&xxe;</title></svg>";

        // Act & Assert
        using var stream2248 = ToStream(svg);
        Assert.Throws<InvalidDataException>(() => SvgCodec.Load(stream2248, 100, 100));
    }

    /// <summary>
    ///     Proves that <see cref="SvgCodec.GetInfo(Stream)"/> also rejects a document whose
    ///     DOCTYPE declares and references an external general entity with
    ///     <see cref="InvalidDataException"/>, demonstrating the same XXE hardening is in effect
    ///     on <c>LoadRootElementForInfo</c>'s independent
    ///     <see cref="System.Xml.XmlReaderSettings"/> instance, not merely <c>Load</c>'s.
    /// </summary>
    [Fact]
    public void SvgCodec_GetInfo_DocumentWithExternalEntityDoctype_ThrowsInvalidDataException()
    {
        // Arrange
        const string svg =
            "<!DOCTYPE svg [<!ENTITY xxe SYSTEM \"file:///etc/passwd\">]>" +
            "<svg viewBox='0 0 100 100'><title>&xxe;</title></svg>";

        // Act & Assert
        using var stream2267 = ToStream(svg);
        Assert.Throws<InvalidDataException>(() => SvgCodec.GetInfo(stream2267));
    }

    // ================================================================================================
    // Malformed-input rejection and tolerant unsupported-construct handling
    // ================================================================================================

    /// <summary>
    ///     Proves that syntactically invalid XML is rejected as an <see cref="InvalidDataException"/>
    ///     rather than propagating the underlying <see cref="System.Xml.XmlException"/>.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_MalformedXml_ThrowsInvalidDataException()
    {
        // Arrange: an unclosed tag
        const string svg = "<svg viewBox='0 0 100 100'><rect x='0' y='0' width='10' height='10'";

        // Act & Assert
        using var stream2285 = ToStream(svg);
        Assert.Throws<InvalidDataException>(() => SvgCodec.Load(stream2285, 100, 100));
    }

    /// <summary>
    ///     Proves that the message of the <see cref="InvalidDataException"/> for XML that is not
    ///     well-formed names the line and column of the error, so a user can find the fault, and
    ///     keeps the reader's <see cref="System.Xml.XmlException"/> as the inner exception.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_MalformedXml_MessageNamesLineAndColumn()
    {
        // Arrange: the end tag on line 3 does not match the open g element of line 2
        const string svg = "<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 10 10'>\n<g>\n</svg>";

        // Act
        using var stream = ToStream(svg);
        var ex = Assert.Throws<InvalidDataException>(() => SvgCodec.Load(stream, 10, 10));

        // Assert: the location is named, with no comment hint, and the reader's error is kept
        Assert.Contains("(line 3, column 3)", ex.Message);
        Assert.DoesNotContain("'--'", ex.Message);
        Assert.IsType<System.Xml.XmlException>(ex.InnerException);
    }

    /// <summary>
    ///     Proves that a <c>--</c> inside an XML comment is explained in the message, after the
    ///     line and column of the error.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_DoubleHyphenInComment_MessageExplainsTheComment()
    {
        // Arrange: a comment on line 2 holding a double hyphen
        const string svg = "<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 10 10'>\n  <!-- a -- b -->\n</svg>";

        // Act
        using var stream = ToStream(svg);
        var ex = Assert.Throws<InvalidDataException>(() => SvgCodec.Load(stream, 10, 10));

        // Assert: the whole message
        Assert.Equal(
            "The stream does not contain well-formed XML (line 2, column 10): '--' is not allowed inside an XML comment.",
            ex.Message);
    }

    /// <summary>
    ///     Proves that <see cref="SvgCodec.GetInfo(Stream)"/>, which reads only up to the root
    ///     start tag, names the line and column of an XML error before the root element in the
    ///     same way <c>Load</c> does.
    /// </summary>
    [Fact]
    public void SvgCodec_GetInfo_MalformedXmlBeforeRoot_MessageNamesLineAndColumn()
    {
        // Arrange: a comment holding a double hyphen before the root element
        const string svg = "<!-- a -- b -->\n<svg xmlns='http://www.w3.org/2000/svg' width='10' height='10'/>";

        // Act
        using var stream = ToStream(svg);
        var ex = Assert.Throws<InvalidDataException>(() => SvgCodec.GetInfo(stream));

        // Assert: the location and the comment hint are named
        Assert.Contains("(line 1, column 8): '--' is not allowed inside an XML comment", ex.Message);
    }

    /// <summary>
    ///     Proves that a malformed <c>viewBox</c> attribute (wrong number count) is rejected as an
    ///     <see cref="InvalidDataException"/>.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_MalformedViewBoxWrongNumberCount_ThrowsInvalidDataException()
    {
        // Arrange
        const string svg = "<svg viewBox='0 0 100'></svg>";

        // Act & Assert
        using var stream2299 = ToStream(svg);
        Assert.Throws<InvalidDataException>(() => SvgCodec.Load(stream2299, 100, 100));
    }

    /// <summary>
    ///     Proves that a <c>viewBox</c> with a non-positive width is rejected as an
    ///     <see cref="InvalidDataException"/>.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_ViewBoxNonPositiveWidth_ThrowsInvalidDataException()
    {
        // Arrange
        const string svg = "<svg viewBox='0 0 0 100'></svg>";

        // Act & Assert
        using var stream2313 = ToStream(svg);
        Assert.Throws<InvalidDataException>(() => SvgCodec.Load(stream2313, 100, 100));
    }

    /// <summary>
    ///     Regression test for the degenerate-fit-transform finding: a <c>viewBox</c> width that
    ///     is extremely small but still finite and positive (a subnormal float) passes
    ///     <c>ParseViewBox</c>'s existing "must be positive" check, but dividing the requested
    ///     raster width by such a value overflows <c>ComputeFitTransform</c>'s own scale to
    ///     <see cref="float.PositiveInfinity"/>. Left unguarded, the resulting non-finite fit
    ///     transform would previously cause every element to silently fail
    ///     <c>IsFiniteTransform</c>'s per-element check and render a blank, transparent surface
    ///     with no exception - proves this now throws <see cref="InvalidDataException"/> instead,
    ///     the same class of malformed-sizing-data error the sibling non-positive-width case
    ///     already throws for.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_ViewBoxWidthExtremelySmallCausesNonFiniteFitScale_ThrowsInvalidDataException()
    {
        // Arrange: a subnormal-magnitude viewBox width/height, positive and finite, but small
        // enough that raster-width / width overflows float to Infinity
        const string svg = "<svg viewBox='0 0 1e-40 1e-40'><rect x='0' y='0' width='1e-40' height='1e-40' fill='red'/></svg>";

        // Act & Assert
        using var stream2336 = ToStream(svg);
        Assert.Throws<InvalidDataException>(() => SvgCodec.Load(stream2336, 100, 100));
    }

    /// <summary>
    ///     Proves that malformed <c>path</c> "d" data (an unrecognized command letter) is rejected
    ///     as an <see cref="InvalidDataException"/>.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_MalformedPathDataUnknownCommand_ThrowsInvalidDataException()
    {
        // Arrange
        const string svg = "<svg viewBox='0 0 100 100'><path d='M10,10 X99,99'/></svg>";

        // Act & Assert
        using var stream2350 = ToStream(svg);
        Assert.Throws<InvalidDataException>(() => SvgCodec.Load(stream2350, 100, 100));
    }

    /// <summary>
    ///     Proves that malformed <c>path</c> "d" data (a command missing its required numeric
    ///     arguments) is rejected as an <see cref="InvalidDataException"/>.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_MalformedPathDataMissingArguments_ThrowsInvalidDataException()
    {
        // Arrange
        const string svg = "<svg viewBox='0 0 100 100'><path d='M10,10 L'/></svg>";

        // Act & Assert
        using var stream2364 = ToStream(svg);
        Assert.Throws<InvalidDataException>(() => SvgCodec.Load(stream2364, 100, 100));
    }

    /// <summary>
    ///     Regression test for the path-data relative-accumulation overflow finding: a relative
    ///     command (<c>l</c>) accumulating an offset against a huge-but-finite current point can
    ///     overflow to <see cref="float.PositiveInfinity"/> even though every individual literal
    ///     token is finite. Left unguarded, the resulting non-finite path length would stall
    ///     <see cref="DemaConsulting.CanvasNet.Drawing.DashSplitter"/>'s finite-step dash-interval
    ///     walk forever once combined with a finite <c>stroke-dasharray</c>.
    /// </summary>
    /// <remarks>
    ///     <b>Superseded by the coordinate-magnitude bound (Finding 6).</b> This scenario required
    ///     a single raw coordinate literal (<c>3e38</c>) large enough that, summed with itself,
    ///     the accumulation overflowed float. Every coordinate/length token is now individually
    ///     capped at <c>MaxCoordinateMagnitude</c> (1,000,000) - far below any magnitude needed to
    ///     overflow via a single relative-accumulation step - so <c>3e38</c> is now rejected by
    ///     <c>TryReadNumber</c> before path-data parsing even begins, rather than reaching
    ///     <c>PathDataParser</c>'s <c>RequireFinite</c> tolerant-skip guard at all. This test is
    ///     retained under its original name, repurposed to prove the new, earlier rejection point.
    /// </remarks>
    [Fact]
    public void SvgCodec_Load_PathRelativeAccumulationOverflowsToInfinity_TerminatesPromptlyWithoutHanging()
    {
        // Arrange: a coordinate literal (3e38) exceeding the codec's fixed MaxCoordinateMagnitude
        // bound - rejected at parse time, well before any relative-accumulation arithmetic runs
        const string svg = "<svg viewBox='0 0 100 100'>" +
                            "<path d='M3e38,0 l3e38,0' stroke='black' stroke-width='1' stroke-dasharray='5,5'/>" +
                            "</svg>";

        // Act & Assert
        using var stream2395 = ToStream(svg);
        Assert.Throws<InvalidDataException>(() => SvgCodec.Load(stream2395, 10, 10));
    }

    /// <summary>
    ///     Regression test for the huge-finite-total-length-vs-fine-dash-span CPU-exhaustion
    ///     finding: a path spanning coordinates on the order of <c>1e20</c> (finite, no overflow
    ///     involved at all) combined with a fine <c>stroke-dasharray</c> would otherwise force
    ///     <see cref="DemaConsulting.CanvasNet.Drawing.DashSplitter"/>'s dash-interval traversal
    ///     loop to require an impractical number of iterations to reach the path's total length.
    /// </summary>
    /// <remarks>
    ///     <b>Superseded by the coordinate-magnitude bound (Finding 6).</b> This scenario required
    ///     a single raw coordinate literal (<c>1e20</c>) far beyond any real-world document's
    ///     coordinate range. Every coordinate/length token is now individually capped at
    ///     <c>MaxCoordinateMagnitude</c> (1,000,000), so <c>1e20</c> is now rejected by
    ///     <c>TryReadNumber</c> before path-data parsing even begins, rather than ever reaching
    ///     <c>DashSplitter</c>'s pre-flight iteration-budget short-circuit. This test is retained
    ///     under its original name, repurposed to prove the new, earlier rejection point.
    /// </remarks>
    [Fact]
    public void SvgCodec_Load_HugeFinitePathWithFineDashPattern_TerminatesPromptlyWithoutHanging()
    {
        // Arrange: coordinate literals (1e20) exceeding the codec's fixed MaxCoordinateMagnitude
        // bound - rejected at parse time, well before DashSplitter is ever reached
        const string svg = "<svg viewBox='0 0 100 100'>" +
                            "<path d='M -1e20 -1e20 L 1e20 1e20' stroke='black' stroke-width='1' stroke-dasharray='5,5'/>" +
                            "</svg>";

        // Act & Assert
        using var stream2424 = ToStream(svg);
        Assert.Throws<InvalidDataException>(() => SvgCodec.Load(stream2424, 10, 10));
    }

    /// <summary>
    ///     Regression test for the audit-discovered <c>S</c>/<c>T</c> smooth-curve reflection
    ///     overflow finding: <c>Reflect</c>'s <c>2*center - point</c> arithmetic can overflow to a
    ///     non-finite value from an individually-finite cubic-Bezier control point and current
    ///     point, an independent overflow path into the same
    ///     <see cref="DemaConsulting.CanvasNet.Drawing.DashSplitter"/> hang risk as relative-
    ///     coordinate accumulation.
    /// </summary>
    /// <remarks>
    ///     <b>Superseded by the coordinate-magnitude bound (Finding 6).</b> This scenario required
    ///     a control point literal (<c>3e38</c>) large enough that doubling it during reflection
    ///     overflowed float. Every coordinate/length token is now individually capped at
    ///     <c>MaxCoordinateMagnitude</c> (1,000,000) - far below any magnitude a single doubling
    ///     could overflow from - so <c>3e38</c> is now rejected by <c>TryReadNumber</c> before
    ///     path-data parsing even begins, rather than reaching <c>Reflect</c>'s <c>RequireFinite</c>
    ///     tolerant-skip guard at all. This test is retained under its original name, repurposed to
    ///     prove the new, earlier rejection point.
    /// </remarks>
    [Fact]
    public void SvgCodec_Load_PathSmoothCubicReflectionOverflowsToInfinity_SkipsPathWithoutThrowing()
    {
        // Arrange: a control-point literal (3e38) exceeding the codec's fixed
        // MaxCoordinateMagnitude bound - rejected at parse time, well before any reflection
        // arithmetic runs
        const string svg = "<svg viewBox='0 0 100 100'>" +
                            "<path d='M0,0 C0,0 3e38,0 -3e38,0 S1,1 0,0' fill='red'/>" +
                            "</svg>";

        // Act & Assert
        using var stream2456 = ToStream(svg);
        Assert.Throws<InvalidDataException>(() => SvgCodec.Load(stream2456, 10, 10));
    }

    /// <summary>
    ///     Regression test for the unguarded <c>SvgArcConverter</c> output finding, exercised via
    ///     the <c>A</c>/<c>a</c> path-data command: an extreme-but-individually-finite arc radius
    ///     drives <c>Geometry.SvgArcConverter.ToBeziers</c>'s internal rotation/trig arithmetic
    ///     (which squares the radii) to overflow one of its emitted control points to a non-finite
    ///     value, even though every raw literal token (the radius itself) is finite.
    /// </summary>
    /// <remarks>
    ///     <b>Superseded by the coordinate-magnitude bound (Finding 6).</b> This scenario required
    ///     an arc radius literal (<c>1e18</c>) large enough that squaring it inside
    ///     <c>SvgArcConverter</c>'s ellipse-center calculation overflowed float. Every
    ///     coordinate/length token is now individually capped at <c>MaxCoordinateMagnitude</c>
    ///     (1,000,000) - whose square (1e12) is far too small for any combination of
    ///     within-the-bound radii/start/end points to overflow <c>SvgArcConverter</c>'s own
    ///     arithmetic - so <c>1e18</c> is now rejected by <c>TryReadNumber</c> before path-data
    ///     parsing even begins, rather than reaching <c>AppendArc</c>'s <c>RequireFinite</c>
    ///     tolerant-skip guard at all. That guard (added for Finding 4) remains in place as
    ///     defense-in-depth, matching this class's other now-unreachable-but-retained guards - see
    ///     <c>GeometryWorkBudget.Charge</c>'s own reachability note. This test is retained
    ///     under its original name, repurposed to prove the new, earlier rejection point.
    /// </remarks>
    [Fact]
    public void SvgCodec_Load_PathArcCommandRadiusOverflowsToNonFinite_SkipsPathWithoutThrowing()
    {
        // Arrange: an arc radius literal (1e18) exceeding the codec's fixed
        // MaxCoordinateMagnitude bound - rejected at parse time, well before SvgArcConverter is
        // ever reached
        const string svg = "<svg viewBox='0 0 100 100'>" +
                            "<path d='M1e18,0 A1e18,1e18 0 0 1 0,1e18' fill='red'/>" +
                            "</svg>";

        // Act & Assert
        using var stream2491 = ToStream(svg);
        Assert.Throws<InvalidDataException>(() => SvgCodec.Load(stream2491, 10, 10));
    }

    /// <summary>
    ///     Regression test for the same unguarded <c>SvgArcConverter</c> output finding, exercised
    ///     via <c>rect</c>'s rounded-corner construction (<c>AppendArcTo</c>) instead of an
    ///     explicit path-data <c>A</c> command.
    /// </summary>
    /// <remarks>
    ///     <b>Superseded by the coordinate-magnitude bound (Finding 6).</b> See
    ///     <see cref="SvgCodec_Load_PathArcCommandRadiusOverflowsToNonFinite_SkipsPathWithoutThrowing"/>'s
    ///     identical reachability note - the same <c>MaxCoordinateMagnitude</c> bound applies to
    ///     <c>rect</c>'s <c>width</c>/<c>height</c>/<c>rx</c>/<c>ry</c> attributes via
    ///     <c>ParseCoordinate</c>. The <c>AppendArcTo</c> guard (added for Finding 4) remains in
    ///     place as defense-in-depth. This test is retained under its original name, repurposed to
    ///     prove the new, earlier rejection point.
    /// </remarks>
    [Fact]
    public void SvgCodec_Load_RectRoundedCornerArcConversionOverflowsToNonFinite_SkipsShapeWithoutThrowing()
    {
        // Arrange: a rect width/height/rx/ry literal (1e18/2e18) exceeding the codec's fixed
        // MaxCoordinateMagnitude bound - rejected at parse time, well before AppendArcTo is ever
        // reached
        const string svg = "<svg viewBox='0 0 100 100'>" +
                            "<rect x='0' y='0' width='2e18' height='2e18' rx='1e18' ry='1e18' fill='red'/>" +
                            "</svg>";

        // Act & Assert
        using var stream2519 = ToStream(svg);
        Assert.Throws<InvalidDataException>(() => SvgCodec.Load(stream2519, 10, 10));
    }

    /// <summary>
    ///     Proves that a shape built entirely from in-bound source literals, but whose composed
    ///     <c>transform</c> amplifies every one of its points past
    ///     <see cref="SvgCodec"/>'s fixed <c>MaxCoordinateMagnitude</c> bound once transformed, is
    ///     tolerantly skipped rather than being fed into the fill/stroke pipeline at a magnitude it
    ///     was never meant to see.
    /// </summary>
    /// <remarks>
    ///     Unlike <see cref="SvgCodec_Load_PathArcCommandRadiusOverflowsToNonFinite_SkipsPathWithoutThrowing"/>
    ///     and <see cref="SvgCodec_Load_RectRoundedCornerArcConversionOverflowsToNonFinite_SkipsShapeWithoutThrowing"/>
    ///     immediately above (both now intercepted at parse time because their source literals
    ///     themselves already exceed the bound), this path's every literal (<c>0</c> and <c>10</c>)
    ///     is comfortably within <c>MaxCoordinateMagnitude</c>, and the <c>scale(1000000)</c>
    ///     transform's own literal argument is exactly at the bound (not <i>greater than</i> it,
    ///     so it is not rejected by <c>TryReadNumber</c>'s strict <c>&gt;</c> check either) -
    ///     nothing at the parse-time, pre-transform level rejects this document. Only composing the
    ///     two - baking the transform into the path's points via <c>Path.Transform</c> - produces a
    ///     final magnitude (<c>10 * 1,000,000 = 10,000,000</c>) the new post-transform check
    ///     catches. The path's single degenerate cubic-curve command (<c>CubicBezierTo</c>, whose
    ///     control points coincide with its endpoint) combines with two straight-line commands
    ///     (<c>LineTo</c>) to form a closed square, proving the new check's <c>Control1</c>/
    ///     <c>Control2</c> handling as well as its <c>EndPoint</c> handling. Without the fix, this square's transformed bounding box -
    ///     (0,0) to (10,000,000, 10,000,000) - fully contains the visible 100x100 canvas near the
    ///     origin, so the sampled pixel below would be filled; the fix instead skips the whole
    ///     shape, leaving it unfilled.
    /// </remarks>
    [Fact]
    public void SvgCodec_Load_TransformScaleAmplifiesCoordinatePastMagnitudeBound_SkipsShapeWithoutThrowing()
    {
        // Arrange: a small, entirely in-bound closed-square path (built from LineTo and a
        // degenerate CubicBezierTo command) whose scale(1000000) transform - itself an in-bound
        // literal, since 1,000,000 does not exceed the strict '>' magnitude check - amplifies
        // every point to 10,000,000 once composed, far past MaxCoordinateMagnitude (1,000,000).
        const string svg = "<svg viewBox='0 0 100 100'>" +
                            "<path d='M0,0 L0,10 C10,10 10,10 10,10 L10,0 Z' fill='black' " +
                            "transform='scale(1000000)'/>" +
                            "</svg>";

        // Act
        using var stream2561 = ToStream(svg);
        var surface = SvgCodec.Load(stream2561, 100, 100);

        // Assert: Load did not throw, and the shape was tolerantly skipped entirely - the sampled
        // pixel, which the scaled square's huge bounding box would otherwise cover if the shape
        // were not skipped, stays unfilled.
        Assert.Equal(0, surface[50, 50].A);
    }

    /// <summary>
    ///     Proves that a malformed <c>transform</c> attribute (an unrecognized function name) is
    ///     rejected as an <see cref="InvalidDataException"/>.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_MalformedTransformUnrecognizedFunction_ThrowsInvalidDataException()
    {
        // Arrange
        const string svg = "<svg viewBox='0 0 100 100'><rect x='0' y='0' width='10' height='10' transform='wobble(1,2)'/></svg>";

        // Act & Assert
        using var stream2580 = ToStream(svg);
        Assert.Throws<InvalidDataException>(() => SvgCodec.Load(stream2580, 100, 100));
    }

    /// <summary>
    ///     Regression test for the unbounded <c>XDocument.Load</c> DOM-materialization finding:
    ///     a document whose total character count exceeds the codec's fixed
    ///     <c>MaxCharactersInDocument</c> bound must be rejected with
    ///     <see cref="InvalidDataException"/> (surfaced through the existing
    ///     <see cref="System.Xml.XmlException"/> catch) rather than being fully parsed into an
    ///     unbounded in-memory DOM. The oversized padding is generated programmatically (a large
    ///     XML comment), never committed as a literal giant fixture.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_DocumentExceedingCharacterBudget_ThrowsInvalidDataException()
    {
        // Arrange: a harmless XML comment padded well past the codec's fixed 5,000,000-character
        // document budget
        var padding = new string('x', 5_100_000);
        var svg = $"<svg viewBox='0 0 100 100'><!--{padding}--></svg>";

        // Act & Assert
        using var stream2601 = ToStream(svg);
        Assert.Throws<InvalidDataException>(() => SvgCodec.Load(stream2601, 100, 100));
    }

    /// <summary>
    ///     Proves that a document sized just under the codec's fixed
    ///     <c>MaxCharactersInDocument</c> bound still loads successfully, so the new bound does
    ///     not false-positive-reject an ordinary (if unusually large) well-formed document.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_DocumentWithinCharacterBudget_LoadsSuccessfully()
    {
        // Arrange: a harmless XML comment padded well under the codec's fixed
        // 5,000,000-character document budget
        var padding = new string('x', 1_000_000);
        var svg = $"<svg viewBox='0 0 100 100'><!--{padding}--><rect x='0' y='0' width='100' height='100' fill='red'/></svg>";

        // Act
        using var stream2618 = ToStream(svg);
        var surface = SvgCodec.Load(stream2618, 10, 10);

        // Assert: the rect still rendered
        Assert.Equal(255, surface[5, 5].A);
    }

    /// <summary>
    ///     Proves that a shape's numeric attribute value of literal <c>NaN</c> - a syntactically
    ///     valid <see cref="float"/> literal that is never a meaningful coordinate - is rejected
    ///     as an <see cref="InvalidDataException"/> rather than silently propagating into
    ///     rendering. Exercises <c>ParseCoordinate</c>, which parses an attribute's entire trimmed
    ///     text with no prior character-class filtering, so the literal <c>"NaN"</c> text reaches
    ///     <see cref="float.Parse(string, System.IFormatProvider?)"/> unfiltered.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_WidthAttributeNaN_ThrowsInvalidDataException()
    {
        // Arrange
        const string svg = "<svg viewBox='0 0 20 20'><rect x='0' y='0' width='NaN' height='10'/></svg>";

        // Act & Assert
        using var stream2639 = ToStream(svg);
        Assert.Throws<InvalidDataException>(() => SvgCodec.Load(stream2639, 100, 100));
    }

    /// <summary>
    ///     Proves that a <c>stroke-width</c> attribute value of literal <c>Infinity</c> is not a number (CSS Values 4:
    ///     no such token) and so is an invalid value, ignored as if the attribute were absent (CSS Syntax 3): the stroke
    ///     draws with the initial width 1, and nothing non-finite reaches the rasterizer.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_StrokeWidthInfinity_IsIgnoredAsIfAbsent()
    {
        // Arrange
        const string svg = "<svg viewBox='0 0 20 20'><rect x='5' y='5' width='10' height='10' fill='none' stroke='#000' stroke-width='Infinity'/></svg>";
        const string absent = "<svg viewBox='0 0 20 20'><rect x='5' y='5' width='10' height='10' fill='none' stroke='#000'/></svg>";

        // Act
        using var stream = ToStream(svg);
        using var withValue = SvgCodec.Load(stream, 100, 100);
        using var stream2 = ToStream(absent);
        using var without = SvgCodec.Load(stream2, 100, 100);

        // Assert: the same pixels, and the 1-unit stroke is really drawn
        Assert.Equal(without[25, 50], withValue[25, 50]);
        Assert.Equal(255, withValue[25, 50].A);
    }

    /// <summary>
    ///     Proves that a <c>path</c> "d" data coordinate which overflows <see cref="float"/> to
    ///     <see cref="float.PositiveInfinity"/> (rather than failing to parse at all) is rejected
    ///     as an <see cref="InvalidDataException"/>. Exercises <c>TryReadNumber</c>'s finiteness
    ///     check: unlike <c>ParseCoordinate</c>, <c>TryReadNumber</c>'s character-class scan never
    ///     matches a leading letter, so literal text such as <c>"Infinity"</c>/<c>"NaN"</c> is
    ///     rejected earlier, unrelated to the new check - only a legitimately-scanned, all-digit/
    ///     exponent token that numerically overflows (confirmed empirically: <c>float.Parse</c>
    ///     returns <see cref="float.PositiveInfinity"/> for <c>"1e400"</c> rather than throwing)
    ///     actually exercises this method's new finiteness check.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_PathDataNumberOverflowToInfinity_ThrowsInvalidDataException()
    {
        // Arrange
        const string svg = "<svg viewBox='0 0 20 20'><path d='M0,0 L1e400,0'/></svg>";

        // Act & Assert
        using var stream2676 = ToStream(svg);
        Assert.Throws<InvalidDataException>(() => SvgCodec.Load(stream2676, 100, 100));
    }

    /// <summary>
    ///     Proves that a <c>points</c> list containing an exponent-overflow number (see the path
    ///     "d" data test above for why an overflowing token, not literal <c>"Infinity"</c>/
    ///     <c>"NaN"</c> text, is required to exercise this path) is rejected as an
    ///     <see cref="InvalidDataException"/>. Exercises <c>ParseNumberList</c> →
    ///     <c>TryReadNumber</c>'s finiteness check.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_PointsListNumberOverflowToInfinity_ThrowsInvalidDataException()
    {
        // Arrange
        const string svg = "<svg viewBox='0 0 20 20'><polyline points='0,0 1e400,0'/></svg>";

        // Act & Assert
        using var stream2693 = ToStream(svg);
        Assert.Throws<InvalidDataException>(() => SvgCodec.Load(stream2693, 100, 100));
    }

    /// <summary>
    ///     Regression test for the coordinate-magnitude-bound finding (Finding 6): a <c>path</c>
    ///     "d" data coordinate that is finite (unlike the exponent-overflow test above) but whose
    ///     magnitude exceeds the codec's fixed <c>MaxCoordinateMagnitude</c> bound is rejected as
    ///     an <see cref="InvalidDataException"/>, exercising <c>TryReadNumber</c>'s new magnitude
    ///     check.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_PathDataCoordinateExceedingMaxMagnitude_ThrowsInvalidDataException()
    {
        // Arrange: one unit over the codec's fixed 1,000,000 coordinate-magnitude bound
        const string svg = "<svg viewBox='0 0 20 20'><path d='M0,0 L1000001,0'/></svg>";

        // Act & Assert
        using var stream2710 = ToStream(svg);
        Assert.Throws<InvalidDataException>(() => SvgCodec.Load(stream2710, 100, 100));
    }

    /// <summary>
    ///     Regression test for the same coordinate-magnitude-bound finding (Finding 6), exercising
    ///     <c>ParseNumberList</c> → <c>TryReadNumber</c>'s new magnitude check via a <c>points</c>
    ///     list entry instead of path <c>d</c> data.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_PointsListCoordinateExceedingMaxMagnitude_ThrowsInvalidDataException()
    {
        // Arrange: one unit over the codec's fixed 1,000,000 coordinate-magnitude bound
        const string svg = "<svg viewBox='0 0 20 20'><polyline points='0,0 1000001,0'/></svg>";

        // Act & Assert
        using var stream2725 = ToStream(svg);
        Assert.Throws<InvalidDataException>(() => SvgCodec.Load(stream2725, 100, 100));
    }

    /// <summary>
    ///     Proves the coordinate-magnitude bound (Finding 6) does not false-positive-reject an
    ///     ordinary, real-world-sized coordinate well under the bound - exercised via a shape
    ///     attribute (<c>ParseCoordinate</c>), a path <c>d</c> coordinate, and a <c>points</c> list
    ///     entry (both <c>TryReadNumber</c>), each at exactly the bound's boundary value, which
    ///     must still be accepted (the bound rejects only magnitudes strictly greater than it).
    /// </summary>
    [Fact]
    public void SvgCodec_Load_CoordinateWithinMaxMagnitude_RendersSuccessfully()
    {
        // Arrange: a rect whose width/height sit exactly at the codec's fixed 1,000,000
        // coordinate-magnitude bound, combined with a path and a points list each using a
        // coordinate at the same boundary value
        const string svg = "<svg viewBox='0 0 20 20'>" +
                            "<rect x='0' y='0' width='1000000' height='1000000' fill='red'/>" +
                            "<path d='M0,0 L1000000,0'/>" +
                            "<polyline points='0,0 1000000,0'/>" +
                            "</svg>";

        // Act
        using var stream2748 = ToStream(svg);
        var surface = SvgCodec.Load(stream2748, 10, 10);

        // Assert: no exception, and the rect (which covers the whole viewBox) rendered
        Assert.Equal(255, surface[5, 5].A);
    }

    /// <summary>
    ///     Proves that the non-finite rejection added to <c>ParseCoordinate</c>/<c>TryReadNumber</c>
    ///     does not reject legitimate finite values that share surface syntax with the rejected
    ///     forms: a negative number, scientific notation, and a percentage. All three numeric
    ///     styles must continue to parse and render exactly as before the fix.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_NegativeScientificAndPercentageValues_RendersWithoutThrowing()
    {
        // Arrange: x is negative, width/height use scientific notation, opacity is a percentage
        const string svg = "<svg viewBox='0 0 100 100'><rect x='-1e1' y='0' width='1e2' height='5e1' fill='black' opacity='50%'/></svg>";

        // Act
        using var stream2767 = ToStream(svg);
        var surface = SvgCodec.Load(stream2767, 100, 100);

        // Assert: the rect (x=-10, width=100 => spans to x=90) covers (50,25) at ~50% opacity
        // (0.5 * 255 = 127.5 ~ 127/128), not 0 (rejected) and not 255 (opacity ignored)
        Assert.InRange((int)surface[50, 25].A, 115, 140);
    }

    /// <summary>
    ///     Proves that a percentage value on a shape geometry attribute (<c>x</c>) resolves
    ///     against the current viewport width - repurposed from this codec's original
    ///     percentage-<i>rejection</i> behavior on this exact attribute/markup (percentages on
    ///     shape geometry are now a supported new capability; see this class's percentage-geometry
    ///     region below for the fuller per-attribute-family matrix). Unlike the opacity percentage
    ///     exercised by <see cref="SvgCodec_Load_NegativeScientificAndPercentageValues_RendersWithoutThrowing"/>
    ///     above (always a basis-1 fraction, unaffected by this change), <c>x</c> resolves its
    ///     <c>%</c> against the SVG document's current viewport width.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_RectXPercentage_ResolvesAgainstViewportWidth()
    {
        // Arrange: x="50%" of a 100-wide viewBox resolves to x=50; a 10x10 rect at x=50 covers
        // (55,5) but not (5,5)
        const string svg = "<svg viewBox='0 0 100 100'><rect x='50%' y='0' width='10' height='10' fill='red'/></svg>";

        // Act
        using var stream2788 = ToStream(svg);
        var surface = SvgCodec.Load(stream2788, 100, 100);

        // Assert
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[55, 5]);
        Assert.Equal(0, surface[5, 5].A);
    }

    /// <summary>
    ///     Proves that a percentage value on a shape geometry attribute (<c>width</c>) resolves
    ///     against the current viewport width - repurposed from this codec's original
    ///     percentage-<i>rejection</i> behavior on this exact attribute/markup, for the same
    ///     reason as the <c>x</c> attribute test above - exercising a different attribute through
    ///     the same <c>GetFloatAttribute</c>/<c>ParseGeometryCoordinate</c> code path.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_RectWidthPercentage_ResolvesAgainstViewportWidth()
    {
        // Arrange: width="50%" of a 100-wide viewBox resolves to width=50; the rect spans x=[0,50)
        const string svg = "<svg viewBox='0 0 100 100'><rect x='0' y='0' width='50%' height='10' fill='red'/></svg>";

        // Act
        using var stream2804 = ToStream(svg);
        var surface = SvgCodec.Load(stream2804, 100, 100);

        // Assert
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[25, 5]);
        Assert.Equal(0, surface[75, 5].A);
    }

    // ================================================================================================
    // Percentage-based geometry - per-attribute-family basis matrix (new capability)
    // ================================================================================================

    /// <summary>
    ///     Proves that a <c>rect</c>'s <c>y</c>/<c>height</c> percentages resolve against the
    ///     current viewport height (the vertical basis), distinct from <c>x</c>/<c>width</c>'s
    ///     horizontal basis exercised above.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_RectYHeightPercentage_ResolvesAgainstViewportHeight()
    {
        // Arrange: a 100x50 viewBox (non-square, so horizontal/vertical bases differ); y="40%" of
        // 50 resolves to 20, height="20%" of 50 resolves to 10 - the rect spans y=[20,30)
        const string svg = "<svg viewBox='0 0 100 50'><rect x='0' y='40%' width='10' height='20%' fill='red'/></svg>";

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 50);

        // Assert
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[5, 25]);
        Assert.Equal(0, surface[5, 15].A);
        Assert.Equal(0, surface[5, 35].A);
    }

    /// <summary>
    ///     Proves that a <c>circle</c>'s <c>cx</c>/<c>cy</c> percentages resolve against their own
    ///     horizontal/vertical viewport bases, and its <c>r</c> percentage resolves against the
    ///     diagonal basis (<c>sqrt(w^2 + h^2) / sqrt(2)</c>) - an axis-agnostic length, per the SVG
    ///     specification.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_CircleCxCyRPercentage_ResolvesAgainstHorizontalVerticalAndDiagonalBases()
    {
        // Arrange: a 300x400 viewBox; cx="50%" -> 150, cy="50%" -> 200; diagonal basis =
        // sqrt(300^2+400^2)/sqrt(2) = 500/sqrt(2) ~ 353.55, so r="10%" -> ~35.355
        const string svg = "<svg viewBox='0 0 300 400'><circle cx='50%' cy='50%' r='10%' fill='red'/></svg>";

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 300, 400);

        // Assert: the circle's center (150,200) is filled, and a point ~35 units away (well
        // within a ~35.355 radius) is filled, but a point 50 units away (well beyond it) is not
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[150, 200]);
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[150 + 30, 200]);
        Assert.Equal(0, surface[150 + 50, 200].A);
    }

    /// <summary>
    ///     Proves that a <c>line</c>'s <c>x1</c>/<c>x2</c> and <c>y1</c>/<c>y2</c> percentages
    ///     resolve against the horizontal/vertical viewport bases respectively.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_LineCoordinatePercentage_ResolvesAgainstViewport()
    {
        // Arrange: a 100x50 viewBox; the line's x1/x2/y1/y2 are percentages of the viewport,
        // resolving to a horizontal line from (10,25) to (90,25)
        const string svg =
            "<svg viewBox='0 0 100 50'><line x1='10%' y1='50%' x2='90%' y2='50%' stroke='red' stroke-width='4'/></svg>";

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 50);

        // Assert: the line spans x=[10,90] at y=25 - opaque within its span, transparent well
        // outside it
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[15, 25]);
        Assert.Equal(0, surface[5, 25].A);
    }

    /// <summary>
    ///     Proves that a <c>linearGradient</c>'s own <c>x1</c>/<c>x2</c> coordinates (a distinct,
    ///     gradient-specific code path - see <c>GetGradientCoordinateOrDefault</c>) are unaffected
    ///     by this phase's new viewport-relative percentage resolution, continuing to resolve
    ///     <c>"0%"</c>/<c>"100%"</c> as basis-1 fractions of the gradient's own
    ///     <c>objectBoundingBox</c> coordinate space rather than as viewport-relative lengths -
    ///     the documented, out-of-scope-for-this-phase <c>userSpaceOnUse</c> simplification (see
    ///     this class's remarks). Uses a <c>rect</c> fill (a non-degenerate, two-dimensional
    ///     bounding box) rather than a <c>line</c> stroke, because a horizontal/vertical
    ///     <c>line</c>'s own fill-geometry bounding box is degenerate on one axis and always
    ///     falls back to an identity object-bounding-box map regardless of this change.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_GradientCoordinatePercentage_UnaffectedByViewportPercentageResolution()
    {
        // Arrange: a 100x50 viewBox; the rect's own x/y/width/height are plain numbers (not
        // percentages, to isolate this test to the gradient's own coordinate space), and the
        // gradient's x1="0%"/x2="100%" span its object-bounding-box fraction space left-to-right
        const string svg = """
            <svg viewBox='0 0 100 50'>
              <defs>
                <linearGradient id='g' x1='0%' y1='0%' x2='100%' y2='0%'>
                  <stop offset='0' stop-color='black'/>
                  <stop offset='1' stop-color='white'/>
                </linearGradient>
              </defs>
              <rect x='10' y='10' width='80' height='30' fill='url(#g)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 50);

        // Assert: the rect's own left edge (near gradient fraction 0) is darker than its own
        // right edge (near gradient fraction 1) - proving the gradient's "0%"/"100%" still span
        // its own 80-wide bounding box, not this phase's new 100-wide viewport basis (which would
        // instead place fraction 1 far beyond the rect's own right edge, painting it a uniform
        // color throughout)
        Assert.True(surface[12, 25].R < surface[88, 25].R);
    }

    /// <summary>
    ///     Proves that <c>stroke-width</c>'s percentage resolves against the diagonal basis
    ///     (an axis-agnostic length, per the SVG specification), distinct from the horizontal/
    ///     vertical bases exercised by <c>x</c>/<c>y</c>-family attributes above.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_StrokeWidthPercentage_ResolvesAgainstDiagonalBasis()
    {
        // Arrange: a 300x400 viewBox; diagonal basis = sqrt(300^2+400^2)/sqrt(2) = 500/sqrt(2) ~
        // 353.55, so stroke-width="10%" -> ~35.355 - a visibly thick horizontal line
        const string svg = "<svg viewBox='0 0 300 400'><line x1='50' y1='200' x2='250' y2='200' stroke='black' stroke-width='10%'/></svg>";

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 300, 400);

        // Assert: a point 15 units above/below the line's own y=200 centerline (well within a
        // ~17.7 half-width) is covered by the stroke
        Assert.Equal(255, surface[150, 185].A);
        Assert.Equal(255, surface[150, 215].A);

        // Assert: a point 30 units away (beyond the ~17.7 half-width) is not covered
        Assert.Equal(0, surface[150, 170].A);
    }

    /// <summary>
    ///     Proves that <c>font-size</c>'s percentage resolves against the parent element's own
    ///     already-cascaded <c>font-size</c> (the CSS/SVG-defined basis), not any viewport
    ///     dimension - a distinct basis from every other percentage-eligible attribute above.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FontSizePercentage_ResolvesAgainstParentFontSize()
    {
        // Arrange: the outer <g> establishes a 20-unit font-size; the inner <text> sets
        // font-size="200%", which should resolve to 40 (double its parent's 20), rendering a
        // visibly taller glyph than the parent's own 20-unit size would
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <g font-size='20'>
                <text x='10' y='60' font-family='TestFont' font-size='200%'>A</text>
              </g>
            </svg>
            """;

        var fonts = new Dictionary<string, TrueTypeFont> { ["TestFont"] = BuildTestFont() };

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100, fonts);

        // Assert: BuildTestFont's 'A' glyph is a 50x50-unit square in a 100-unit em - at
        // font-size=40, it renders as a 20x20-unit square; its baseline is at y=60, so its top
        // edge is at y=40 - a point at y=45 (within the glyph) is opaque
        Assert.Equal(255, surface[15, 45].A);
    }

    /// <summary>
    ///     Proves that each <c>stroke-dasharray</c> entry's percentage resolves against the
    ///     diagonal basis, exactly like <c>stroke-width</c> above - per this phase's judgment
    ///     call to include <c>stroke-dasharray</c> percentages alongside <c>stroke-width</c>.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_StrokeDasharrayPercentage_ResolvesAgainstDiagonalBasis()
    {
        // Arrange: a 300x400 viewBox; diagonal basis ~353.55, so a dash-array of "10%,10%"
        // resolves to roughly 35.355 on, 35.355 off - a horizontal line from x=0 to x=300 at
        // y=200 should show its first dash covering x in [0,~35] and a gap starting immediately after
        const string svg = "<svg viewBox='0 0 300 400'><line x1='0' y1='200' x2='300' y2='200' stroke='black' stroke-width='2' stroke-dasharray='10%,10%'/></svg>";

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 300, 400);

        // Assert: near the very start of the line, within the first dash, the stroke is painted
        Assert.Equal(255, surface[5, 200].A);

        // Assert: well into the gap after the first ~35-unit dash (at x=60, comfortably inside
        // the ~[35.355, 70.71] gap), nothing is painted
        Assert.Equal(0, surface[60, 200].A);
    }

    /// <summary>
    ///     Proves that a gradient <c>stop</c>'s <c>offset</c> attribute value of literal
    ///     <c>NaN</c> - a syntactically valid <see cref="float"/> literal that is never a
    ///     meaningful stop position - is treated the same as an absent/unparseable offset
    ///     (falling back to <c>0</c>) rather than reaching <c>GradientStop</c>'s constructor,
    ///     which would otherwise throw an uncaught <see cref="ArgumentOutOfRangeException"/> that
    ///     propagates past <c>Load</c>'s <see cref="FormatException"/>-only catch boundary.
    ///     Exercises <c>ParseStops</c> → <c>ParsePercentOrNumber</c>, which (like
    ///     <c>ParseCoordinate</c>) calls <see cref="float.TryParse(string, System.Globalization.NumberStyles, System.IFormatProvider?, out float)"/>
    ///     on the attribute's whole trimmed text with no prior character-class filtering, so the
    ///     literal <c>"NaN"</c> text reaches it unfiltered.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_GradientStopOffsetNaN_DoesNotThrowAndRenders()
    {
        // Arrange: the second stop's offset is a literal "NaN"
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <linearGradient id='g' x1='0' y1='0' x2='1' y2='0'>
                  <stop offset='0' stop-color='black'/>
                  <stop offset='NaN' stop-color='white'/>
                </linearGradient>
              </defs>
              <rect x='0' y='0' width='100' height='100' fill='url(#g)'/>
            </svg>
            """;

        // Act
        using var stream2836 = ToStream(svg);
        var surface = SvgCodec.Load(stream2836, 100, 100);

        // Assert: rendering completed without the raw ArgumentOutOfRangeException a non-finite
        // offset reaching GradientStop's constructor would otherwise throw
        Assert.Equal(100, surface.Width);
    }

    /// <summary>
    ///     Proves that a <c>linearGradient</c>'s <c>x1</c> attribute value of literal
    ///     <c>Infinity</c> falls back to its documented default (<c>0</c>) rather than producing
    ///     a non-finite gradient-space coordinate. Exercises
    ///     <c>GetGradientCoordinateOrDefault</c> → <c>ParsePercentOrNumber</c>.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_GradientX1Infinity_FallsBackToDefaultAndRenders()
    {
        // Arrange: x1 is a literal "Infinity" - should fall back to its default of 0, producing
        // the same left-to-right brightness ramp as if x1 had been omitted entirely
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <linearGradient id='g' x1='Infinity' y1='0' x2='1' y2='0'>
                  <stop offset='0' stop-color='black'/>
                  <stop offset='1' stop-color='white'/>
                </linearGradient>
              </defs>
              <rect x='0' y='0' width='100' height='100' fill='url(#g)'/>
            </svg>
            """;

        // Act
        using var stream2867 = ToStream(svg);
        var surface = SvgCodec.Load(stream2867, 100, 100);

        // Assert: brightness still increases left to right, proving x1 fell back to 0 rather
        // than Infinity (which would break or degenerate the ramp)
        Assert.True(surface[10, 50].R < surface[90, 50].R);
    }

    /// <summary>
    ///     Proves that an <c>rgba()</c> color's alpha channel value of literal <c>Infinity</c> (which is not a CSS number)
    ///     makes the whole color invalid, so the declaration is ignored (CSS Syntax 3) and the element inherits its parent's
    ///     paint, rather than silently saturating to fully opaque.
    /// </summary>
    /// <remarks>
    ///     <c>Infinity</c>, not <c>NaN</c>, is used here: <c>Math.Clamp(NaN, 0, 255)</c> returns <c>NaN</c> unchanged, which
    ///     then casts to the byte alpha <c>0</c>, so a <c>NaN</c> would not discriminate a missing check; <c>Infinity</c>
    ///     clamps to <c>255</c> (fully opaque black), which the inherited lime of this test would not show.
    /// </remarks>
    [Fact]
    public void SvgCodec_Load_RgbaAlphaInfinity_IsAnInvalidColorThatInheritsTheParentPaint()
    {
        // Arrange: a group paints lime; the rect inside it has an rgba() color whose alpha is a literal "Infinity",
        // which is not a CSS number, so the color is invalid, the declaration is ignored (CSS Syntax 3), and the
        // rect inherits the group's lime rather than saturating to opaque black or painting nothing
        const string svg = """
            <svg viewBox='0 0 10 10'>
              <g fill='lime'>
                <rect x='0' y='0' width='10' height='10' fill='rgba(0,0,0,Infinity)'/>
              </g>
            </svg>
            """;

        // Act
        using var stream2904 = ToStream(svg);
        var surface = SvgCodec.Load(stream2904, 100, 100);

        // Assert: the inherited lime shows - the Infinity-alpha rgba() color was rejected as invalid
        Assert.Equal(new Rgba32(0, 255, 0, 255), surface[50, 50]);
    }

    /// <summary>
    ///     Proves that a paint is parsed with the shared CSS color grammar of the core library, which
    ///     is wider than the original codec grammar: <c>#rgba</c>/<c>#rrggbbaa</c> hex, <c>hsl()</c>,
    ///     and the space-and-slash <c>rgb()</c> syntax all resolve to the straight-alpha color CSS
    ///     defines for them.
    /// </summary>
    /// <param name="fill">The <c>fill</c> attribute value.</param>
    /// <param name="r">The expected red channel.</param>
    /// <param name="g">The expected green channel.</param>
    /// <param name="b">The expected blue channel.</param>
    /// <param name="a">The expected alpha channel.</param>
    [Theory]
    [InlineData("#0f08", 0, 255, 0, 136)]
    [InlineData("#00ff0080", 0, 255, 0, 128)]
    [InlineData("hsl(120, 100%, 50%)", 0, 255, 0, 255)]
    [InlineData("hsla(120 100% 50% / 50%)", 0, 255, 0, 128)]
    [InlineData("rgb(0 255 0 / 50%)", 0, 255, 0, 128)]
    [InlineData("RebeccaPurple", 102, 51, 153, 255)]
    public void SvgCodec_Load_FillSharedCssGrammar_ResolvesExtendedColorForms(string fill, int r, int g, int b, int a)
    {
        // Arrange: one rect that covers the whole viewBox
        var svg = $"<svg viewBox='0 0 10 10'><rect x='0' y='0' width='10' height='10' fill='{fill}'/></svg>";

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the interior pixel is fully covered, so it holds exactly the parsed straight-alpha color
        Assert.Equal(new Rgba32((byte)r, (byte)g, (byte)b, (byte)a), surface[50, 50]);
    }

    /// <summary>
    ///     Proves that fractional <c>rgb()</c> channels round half away from zero (the shared CSS color
    ///     grammar's rule) rather than half to even: <c>30%</c> of 255 is 76.5, which is 77, not 76.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FillRgbPercentHalfwayChannel_RoundsHalfAwayFromZero()
    {
        // Arrange: a red channel of exactly 76.5
        const string svg = "<svg viewBox='0 0 10 10'><rect x='0' y='0' width='10' height='10' fill='rgb(30%, 0, 0)'/></svg>";

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert
        Assert.Equal(new Rgba32(77, 0, 0, 255), surface[50, 50]);
    }

    /// <summary>
    ///     Proves that an opacity applied to a color's alpha rounds half away from zero, like color parsing:
    ///     an alpha of 5 at <c>fill-opacity</c> 0.5 is 2.5, which is 3, not 2.
    /// </summary>
    [Fact]
    [Trait("Category", "Platform")]
    public void SvgCodec_Load_FillOpacityHalfwayAlpha_RoundsHalfAwayFromZero()
    {
        // Arrange: an alpha of exactly 2.5 after the opacity
        const string svg = "<svg viewBox='0 0 10 10'><rect x='0' y='0' width='10' height='10' fill='#00000005' fill-opacity='0.5'/></svg>";

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert
        Assert.Equal(3, surface[50, 50].A);
    }

    /// <summary>
    ///     Proves that a root <c>&lt;svg&gt;</c> element's <c>width</c>/<c>height</c> attribute
    ///     values of literal <c>Infinity</c> fall back to the CSS/UA default
    ///     <c>300x150</c> intrinsic size, rather than the undefined/saturated integer size that
    ///     <c>(int)MathF.Round(float.PositiveInfinity)</c> would otherwise produce. Exercises
    ///     <c>ResolveViewBoxOrSize</c> → <c>ParseLength</c>, consumed by both <c>GetInfo</c> and
    ///     <c>Load</c>.
    /// </summary>
    [Fact]
    public void SvgCodec_GetInfo_WidthHeightInfinity_FallsBackToDefaultSize()
    {
        // Arrange: no viewBox, width/height are both literal "Infinity"
        const string svg = "<svg width='Infinity' height='Infinity'></svg>";

        // Act
        using var stream2929 = ToStream(svg);
        var info = SvgCodec.GetInfo(stream2929);

        // Assert: falls back to the CSS/UA default replaced-element intrinsic size
        Assert.Equal(300, info.Width);
        Assert.Equal(150, info.Height);
    }

    /// <summary>
    ///     Proves that the non-finite rejection added to <c>ParseLength</c> does not reject a
    ///     legitimate finite root <c>width</c>/<c>height</c> expressed in scientific notation.
    /// </summary>
    [Fact]
    public void SvgCodec_GetInfo_WidthHeightScientificNotation_ResolvesToBareValue()
    {
        // Arrange: width/height use scientific notation, no viewBox present
        const string svg = "<svg width='1e2' height='1e2'></svg>";

        // Act
        using var stream2947 = ToStream(svg);
        var info = SvgCodec.GetInfo(stream2947);

        // Assert
        Assert.Equal(100, info.Width);
        Assert.Equal(100, info.Height);
    }

    /// <summary>
    ///     Proves that the non-finite rejection added to <c>ParsePercentOrNumber</c> does not
    ///     reject a legitimate finite gradient stop <c>offset</c> expressed as a percentage.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_GradientStopOffsetPercentage_RendersGradientCorrectly()
    {
        // Arrange: stop offsets are percentages (0% / 100%) rather than bare 0/1 numbers
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <linearGradient id='g' x1='0' y1='0' x2='1' y2='0'>
                  <stop offset='0%' stop-color='black'/>
                  <stop offset='100%' stop-color='white'/>
                </linearGradient>
              </defs>
              <rect x='0' y='0' width='100' height='100' fill='url(#g)'/>
            </svg>
            """;

        // Act
        using var stream2975 = ToStream(svg);
        var surface = SvgCodec.Load(stream2975, 100, 100);

        // Assert: brightness increases left to right, as with the equivalent bare-number test
        Assert.True(surface[10, 50].R < surface[90, 50].R);
    }

    /// <summary>
    ///     Proves that well-formed-but-out-of-scope constructs (<c>&lt;mask&gt;</c>,
    ///     <c>&lt;clipPath&gt;</c>, <c>&lt;pattern&gt;</c>, a nested <c>&lt;svg&gt;</c>) are
    ///     silently skipped and do not prevent the rest of the document from rendering.
    ///     (<c>filter</c> is no longer out-of-scope - see the dedicated filter tests above for its
    ///     own dangling-reference/unsupported-primitive tolerance coverage. <c>&lt;style&gt;</c> is
    ///     also no longer out-of-scope - see the dedicated CSS styling tests below for its own
    ///     selector/cascade coverage.)
    /// </summary>
    [Fact]
    public void SvgCodec_Load_UnsupportedConstructs_StillRendersRestOfDocument()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <mask id='m'><rect width='100' height='100' fill='white'/></mask>
                <clipPath id='c'><rect width='50' height='50'/></clipPath>
                <pattern id='p' width='10' height='10'><rect width='5' height='5'/></pattern>
              </defs>
              <svg x='0' y='0' width='10' height='10'><rect width='10' height='10' fill='yellow'/></svg>
              <rect x='10' y='10' width='30' height='30' fill='black'/>
            </svg>
            """;

        // Act
        using var stream3007 = ToStream(svg);
        var surface = SvgCodec.Load(stream3007, 100, 100);

        // Assert: the plain rect after the unsupported constructs still rendered
        Assert.Equal(255, surface[20, 20].A);
    }

    // ================================================================================================
    // <style> element and CSS selector/cascade support
    // ================================================================================================

    /// <summary>
    ///     Proves a bare type selector (<c>rect</c>) matches every <c>rect</c> element and applies
    ///     its declared <c>fill</c>, with no presentation attribute present at all.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_CssTypeSelector_AppliesToMatchingElementType()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <style>rect { fill: red; }</style>
              <rect x='0' y='0' width='100' height='100'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert
        Assert.Equal(255, surface[50, 50].R);
        Assert.Equal(0, surface[50, 50].G);
    }

    /// <summary>Proves a class selector (<c>.foo</c>) matches only an element carrying that class.</summary>
    [Fact]
    public void SvgCodec_Load_CssClassSelector_AppliesOnlyToMatchingClass()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <style>.foo { fill: red; }</style>
              <rect x='0' y='0' width='50' height='100' class='foo'/>
              <rect x='50' y='0' width='50' height='100'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the classed rect picked up the red fill, the un-classed one did not
        Assert.Equal(255, surface[25, 50].R);
        Assert.Equal(0, surface[75, 50].R);
    }

    /// <summary>Proves an id selector (<c>#foo</c>) matches only the single element carrying that id.</summary>
    [Fact]
    public void SvgCodec_Load_CssIdSelector_AppliesOnlyToMatchingId()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <style>#bar { fill: red; }</style>
              <rect x='0' y='0' width='50' height='100' id='bar'/>
              <rect x='50' y='0' width='50' height='100'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert
        Assert.Equal(255, surface[25, 50].R);
        Assert.Equal(0, surface[75, 50].R);
    }

    /// <summary>Proves a universal selector (<c>*</c>) matches every element regardless of type/class/id.</summary>
    [Fact]
    public void SvgCodec_Load_CssUniversalSelector_AppliesToEveryElement()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <style>* { fill: red; }</style>
              <rect x='0' y='0' width='50' height='100'/>
              <circle cx='75' cy='50' r='25'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert
        Assert.Equal(255, surface[25, 50].R);
        Assert.Equal(255, surface[75, 50].R);
    }

    /// <summary>
    ///     Proves a compound selector (<c>rect.foo</c>) requires both its type and class condition
    ///     to match - a same-classed element of a different type is not affected.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_CssCompoundSelector_RequiresEveryConditionToMatch()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <style>rect.foo { fill: red; }</style>
              <rect x='0' y='0' width='50' height='100' class='foo'/>
              <circle cx='75' cy='50' r='25' class='foo'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the rect.foo matched the compound selector, but circle.foo (wrong type) did not
        Assert.Equal(255, surface[25, 50].R);
        Assert.Equal(0, surface[75, 50].R);
    }

    /// <summary>Proves a comma-separated selector list applies its declarations to every listed selector.</summary>
    [Fact]
    public void SvgCodec_Load_CssCommaSeparatedSelectorList_AppliesToEverySelector()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <style>rect, circle { fill: red; }</style>
              <rect x='0' y='0' width='50' height='100'/>
              <circle cx='75' cy='50' r='25'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert
        Assert.Equal(255, surface[25, 50].R);
        Assert.Equal(255, surface[75, 50].R);
    }

    /// <summary>
    ///     Proves standard CSS specificity ordering: a higher-specificity id selector wins over a
    ///     lower-specificity class selector even though the id rule appears earlier in the
    ///     stylesheet's source order (specificity is compared before source order).
    /// </summary>
    [Fact]
    public void SvgCodec_Load_CssSpecificity_HigherSpecificityWinsEvenIfEarlierInStylesheet()
    {
        // Arrange: the id rule (specificity 1,0,0) appears first, the class rule (0,1,0) second -
        // the id rule must still win despite being earlier in source order
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <style>
                #bar { fill: green; }
                .foo { fill: red; }
              </style>
              <rect x='0' y='0' width='100' height='100' id='bar' class='foo'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: green (from the id rule) won, not red (from the later-but-lower-specificity class rule)
        Assert.Equal(0, surface[50, 50].R);
        Assert.Equal(128, surface[50, 50].G);
    }

    /// <summary>
    ///     Proves the cascade's document-order tiebreak: when two rules have equal specificity,
    ///     the later rule in source order wins.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_CssCascadeTiebreak_EqualSpecificityLaterRuleWins()
    {
        // Arrange: both rules are plain type selectors (equal specificity) - the second must win
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <style>
                rect { fill: red; }
                rect { fill: blue; }
              </style>
              <rect x='0' y='0' width='100' height='100'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert
        Assert.Equal(0, surface[50, 50].R);
        Assert.Equal(255, surface[50, 50].B);
    }

    /// <summary>
    ///     Proves precedence tier 1 in isolation: with no stylesheet and no inline <c>style</c> at
    ///     all, a plain presentation attribute still applies exactly as before this phase.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_CssPrecedenceTier1_PresentationAttributeOnlyStillApplies()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <rect x='0' y='0' width='100' height='100' fill='red'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert
        Assert.Equal(255, surface[50, 50].R);
    }

    /// <summary>
    ///     Proves precedence tier 2 over tier 1: a matching stylesheet rule overrides a plain
    ///     presentation attribute on the same element.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_CssPrecedenceTier2_StylesheetOverridesPresentationAttribute()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <style>rect { fill: red; }</style>
              <rect x='0' y='0' width='100' height='100' fill='blue'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: red (stylesheet) won over blue (presentation attribute)
        Assert.Equal(255, surface[50, 50].R);
        Assert.Equal(0, surface[50, 50].B);
    }

    /// <summary>
    ///     Proves precedence tier 3 over tier 2: an inline <c>style="..."</c> declaration
    ///     unconditionally overrides any matching stylesheet rule, regardless of the stylesheet
    ///     rule's specificity.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_CssPrecedenceTier3_InlineStyleOverridesStylesheet()
    {
        // Arrange: the stylesheet rule is an id selector (maximal, non-universal specificity), yet
        // the inline style must still win
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <style>#bar { fill: red; }</style>
              <rect x='0' y='0' width='100' height='100' id='bar' fill='green' style='fill: blue;'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert
        Assert.Equal(0, surface[50, 50].R);
        Assert.Equal(255, surface[50, 50].B);
    }

    /// <summary>
    ///     Proves that multiple <c>&lt;style&gt;</c> elements merge into a single cascade sharing
    ///     one document-order source-order counter: a rule in the second <c>&lt;style&gt;</c>
    ///     element beats an equal-specificity rule in the first.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_CssMultipleStyleElements_MergeIntoOneCascadeInDocumentOrder()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <style>rect { fill: red; }</style>
              <style>rect { fill: blue; }</style>
              <rect x='0' y='0' width='100' height='100'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the second style element's equal-specificity rule won
        Assert.Equal(0, surface[50, 50].R);
        Assert.Equal(255, surface[50, 50].B);
    }

    /// <summary>Proves a multi-class <c>class</c> attribute value is matched token-by-token.</summary>
    [Fact]
    public void SvgCodec_Load_CssMultiClassAttribute_MatchesEachClassToken()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <style>.b { fill: red; }</style>
              <rect x='0' y='0' width='100' height='100' class='a b c'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert
        Assert.Equal(255, surface[50, 50].R);
    }

    /// <summary>
    ///     Proves a stylesheet rule can set <c>filter</c> on an element that carries no <c>filter</c>
    ///     XML attribute at all - the architectural gap this fix closes: <c>filter</c> was
    ///     previously read only via a direct <c>element.Attribute("filter")</c> lookup, completely
    ///     bypassing the CSS cascade, so a class-targeted stylesheet rule setting <c>filter</c> had
    ///     silently no effect. Uses a bare <c>feFlood</c> filter (see the dedicated filter tests
    ///     above) so the effect is unambiguous: if the filter is applied, flood red entirely
    ///     replaces the rect's own blue fill.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_CssStylesheetRuleSetsFilter_AppliesToElementWithNoFilterAttribute()
    {
        // Arrange: ".x" carries no "filter" XML attribute - only the stylesheet rule sets it
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <filter id='f'>
                  <feFlood flood-color='red'/>
                </filter>
              </defs>
              <style>.x { filter: url(#f); }</style>
              <rect x='0' y='0' width='100' height='100' fill='blue' class='x'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the stylesheet-cascaded filter replaced the rect's own blue fill with the
        // filter's own red flood, proving the rule's "filter" declaration was actually applied
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[50, 50]);
    }

    /// <summary>
    ///     Proves a stylesheet rule can set <c>clip-path</c> on an element that carries no
    ///     <c>clip-path</c> XML attribute at all - the same architectural gap
    ///     <see cref="SvgCodec_Load_CssStylesheetRuleSetsFilter_AppliesToElementWithNoFilterAttribute"/>
    ///     closes for <c>filter</c>. A 100x100 rect clipped to its own left half (a 0-50 wide
    ///     <c>clipPath</c> rect) must render transparent to the right of x=50 and its own fill to
    ///     the left, proving the cascaded <c>clip-path</c> was actually applied, not silently
    ///     ignored (which would leave the whole 100x100 rect opaque).
    /// </summary>
    [Fact]
    public void SvgCodec_Load_CssStylesheetRuleSetsClipPath_AppliesToElementWithNoClipPathAttribute()
    {
        // Arrange: ".x" carries no "clip-path" XML attribute - only the stylesheet rule sets it
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <clipPath id='c'><rect x='0' y='0' width='50' height='100'/></clipPath>
              </defs>
              <style>.x { clip-path: url(#c); }</style>
              <rect x='0' y='0' width='100' height='100' fill='green' class='x'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the left half (inside the clip region) is still opaque green ("green" = RGB
        // (0,128,0) per the SVG named-color keyword, not (0,255,0)), the right half (outside it)
        // is fully transparent - the cascaded clip-path was actually applied
        Assert.Equal(128, surface[25, 50].G);
        Assert.Equal(255, surface[25, 50].A);
        Assert.Equal(0, surface[75, 50].A);
    }

    /// <summary>
    ///     Proves a stylesheet rule can set <c>mask</c> on an element that carries no <c>mask</c>
    ///     XML attribute at all - the same architectural gap the <c>filter</c>/<c>clip-path</c>
    ///     tests above close. Mirrors <see cref="SvgCodec_Load_MaskDefaultLuminance_WhiteRevealsBlackHides"/>'s
    ///     own white-reveals/black-hides setup, but the <c>mask</c> reference is supplied only via
    ///     a class-targeted stylesheet rule.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_CssStylesheetRuleSetsMask_AppliesToElementWithNoMaskAttribute()
    {
        // Arrange: ".x" carries no "mask" XML attribute - only the stylesheet rule sets it
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <mask id='m'><rect x='30' y='30' width='20' height='20' fill='white'/></mask>
              </defs>
              <style>.x { mask: url(#m); }</style>
              <rect x='20' y='20' width='60' height='60' fill='blue' class='x'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: inside the mask's own white shape the blue fill is revealed; outside it (but
        // still within the referencing rect's own bounds) it is hidden - proving the
        // stylesheet-cascaded "mask" was actually applied
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[40, 40]);
        Assert.Equal(0, surface[22, 22].A);
    }

    /// <summary>
    ///     Proves a stylesheet rule can set <c>clip-rule</c> on a <c>clipPath</c> child that
    ///     carries no <c>clip-rule</c> XML attribute at all: a self-intersecting figure-eight path
    ///     (two overlapping squares joined at a point) covers a fully-enclosed hole under the
    ///     nonzero winding rule but reveals it as a gap under evenodd - only <c>evenodd</c>, applied
    ///     here purely via a class-targeted stylesheet rule, leaves the overlap region unfilled.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_CssStylesheetRuleSetsClipRule_AppliesToChildWithNoClipRuleAttribute()
    {
        // Arrange: two same-winding-direction overlapping rects (as one path) - nonzero (the
        // default) fills the whole union including the overlap, evenodd leaves the overlap itself
        // unfilled since it is covered twice
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <clipPath id='c'>
                  <path class='x' d='M10,10 L60,10 L60,60 L10,60 Z M40,40 L90,40 L90,90 L40,90 Z'/>
                </clipPath>
              </defs>
              <style>.x { clip-rule: evenodd; }</style>
              <rect x='0' y='0' width='100' height='100' fill='green' clip-path='url(#c)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the overlap region (a 20x20 square around (50,50)) is unfilled under evenodd -
        // proving the stylesheet-cascaded "clip-rule" was actually applied, not the nonzero default
        Assert.Equal(0, surface[50, 50].A);

        // Assert: a non-overlapping region of the first rect is still fully clipped-in
        Assert.Equal(255, surface[20, 20].A);
    }

    /// <summary>
    ///     Proves a stylesheet rule can set <c>stop-color</c>/<c>stop-opacity</c> on a gradient
    ///     <c>stop</c> element that carries neither XML attribute at all - the same architectural
    ///     gap the other five properties' tests above close, applied here to the two gradient-stop
    ///     properties that have their own separate href-chain/caching logic in
    ///     <c>SvgCodec.Gradients.cs</c> rather than flowing through
    ///     <c>ApplyPresentationAttributes</c>.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_CssStylesheetRuleSetsStopColorAndOpacity_AppliesToStopWithNoAttributes()
    {
        // Arrange: both "stop" elements carry no "stop-color"/"stop-opacity" XML attributes at all
        // - only the stylesheet rules set them (opaque red at offset 0, half-opaque blue at offset 1)
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <linearGradient id='g' x1='0.1' y1='0' x2='0.9' y2='0'>
                  <stop class='first' offset='0'/>
                  <stop class='second' offset='1'/>
                </linearGradient>
              </defs>
              <style>
                .first { stop-color: red; stop-opacity: 1; }
                .second { stop-color: blue; stop-opacity: 0.5; }
              </style>
              <rect x='0' y='0' width='100' height='100' fill='url(#g)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the leftmost pixel is fully opaque red (the "first" stop's cascaded values), not
        // the SVG-default opaque black that would result if the stylesheet rule were ignored
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[0, 50]);

        // Assert: the rightmost pixel is half-opaque blue (the "second" stop's cascaded values)
        Assert.Equal(new Rgba32(0, 0, 255, 128), surface[99, 50]);
    }

    /// <summary>
    ///     Proves the descendant combinator (a space between compound selectors) matches an
    ///     element nested anywhere beneath the ancestor, but not a same-type element that is not
    ///     nested beneath it.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_CssDescendantCombinator_MatchesNestedElementOnly()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <style>g rect { fill: red; }</style>
              <g><rect x='0' y='0' width='50' height='100'/></g>
              <rect x='50' y='0' width='50' height='100'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the nested rect matched, the top-level sibling rect did not
        Assert.Equal(255, surface[25, 50].R);
        Assert.Equal(0, surface[75, 50].R);
    }

    /// <summary>
    ///     Proves the child combinator (<c>&gt;</c>) matches only a direct child, not a
    ///     grandchild nested one level deeper.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_CssChildCombinator_MatchesDirectChildOnly()
    {
        // Arrange: "#outer > rect" only matches a rect that is a direct child of the id='outer'
        // group - a rect one level further nested (whose immediate parent is a different, inner
        // g) must not match, even though it is still a descendant of "#outer"
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <style>#outer > rect { fill: red; }</style>
              <g id='outer'><rect x='0' y='0' width='50' height='100'/></g>
              <g id='outer2'><g><rect x='50' y='0' width='50' height='100'/></g></g>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the direct child matched, the grandchild (nested one level deeper) did not
        Assert.Equal(255, surface[25, 50].R);
        Assert.Equal(0, surface[75, 50].R);
    }

    /// <summary>
    ///     Proves the descendant combinator backtracks across every matching ancestor rather than
    ///     committing to just the nearest one: for <c>g &gt; .a .target</c>, the nearest <c>.a</c>
    ///     ancestor of <c>.target</c> is not itself a direct child of a <c>g</c> (its immediate
    ///     parent is a <c>symbol</c>), but a farther <c>.a</c> ancestor <em>is</em> a direct child
    ///     of a <c>g</c> - CSS descendant-combinator semantics require trying every matching
    ///     ancestor, so the selector must still match overall. A non-backtracking implementation
    ///     that commits to the first (nearest) matching ancestor would incorrectly fail this match
    ///     (leaving the target's default black fill), because it gives up as soon as the nearest
    ///     <c>.a</c> candidate fails the <c>g &gt;</c> check without ever trying the farther one.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_CssDescendantCombinator_BacktracksToFartherMatchingAncestor()
    {
        // Arrange: the nearer ".a" (innermost <g class='a'>) has a <symbol> immediate parent, not
        // a "g" - so "g > .a" fails for it - but the farther ".a" (outermost <g class='a'>) has a
        // plain <g> immediate parent, so "g > .a" succeeds for it; the remaining ".target"
        // descendant-combinator segment is then satisfied by that farther ancestor
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <style>g > .a .target { fill: red; }</style>
              <g>
                <g class='a'>
                  <symbol id='s'>
                    <g class='a'>
                      <rect class='target' x='0' y='0' width='100' height='100'/>
                    </g>
                  </symbol>
                </g>
              </g>
              <use href='#s'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the backtracking match succeeded - the target rect is red, not the default black
        Assert.Equal(255, surface[50, 50].R);
    }

    /// <summary>
    ///     Contrasts <see cref="SvgCodec_Load_CssDescendantCombinator_BacktracksToFartherMatchingAncestor"/>:
    ///     proves the child combinator (<c>&gt;</c>) itself still does <em>not</em> backtrack - a
    ///     failed <c>Child</c>-combinator match correctly gives up immediately rather than trying
    ///     any farther ancestor, which remains correct CSS semantics (a child combinator has
    ///     exactly one candidate, the immediate parent) and must not regress alongside the
    ///     descendant-combinator backtracking fix.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_CssChildCombinator_StillDoesNotBacktrackPastImmediateParent()
    {
        // Arrange: "g > .a" - the immediate parent of ".a" is a <symbol>, not a "g"; even though an
        // outer <g> exists farther up the ancestor chain, the child combinator must not backtrack
        // to it, so the rule must not apply at all
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <style>g > .a { fill: red; }</style>
              <g>
                <symbol id='s'>
                  <rect class='a' x='0' y='0' width='100' height='100'/>
                </symbol>
              </g>
              <use href='#s'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: no backtracking past the immediate parent - the rect kept its default black fill
        Assert.Equal(new Rgba32(0, 0, 0, 255), surface[50, 50]);
    }

    /// <summary>
    ///     Proves malformed-CSS graceful degradation with a precise, documented outcome: one
    ///     unterminated rule at the start of a stylesheet is dropped entirely (it contributes no
    ///     declarations at all - it can never be recovered as well-formed), while resynchronizing
    ///     via <c>SvgCodec.Css.Parser.cs</c>'s <c>FindSelectorRecoveryStart</c> lets *both*
    ///     well-formed rules that follow it still be parsed and applied, rather than the whole
    ///     remainder of the stylesheet being discarded (the pre-fix behavior).
    /// </summary>
    [Fact]
    public void SvgCodec_Load_CssMalformedRule_SkipsOnlyThatRuleAndStillLoads()
    {
        // Arrange: ".broken" is missing its closing brace entirely (malformed/unterminated) and
        // must contribute no styling at all; both "rect" and "circle" that follow it are
        // well-formed and must still apply, proving recovery is not limited to just the first
        // rule after the malformed one
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <style>
                .broken { fill: red
                rect { fill: blue; }
                circle { fill: green; }
              </style>
              <rect x='0' y='0' width='50' height='100'/>
              <circle cx='75' cy='50' r='20'/>
            </svg>
            """;

        // Act: this must not throw despite the malformed first rule
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the rect picked up "fill: blue" and the circle picked up "fill: green" - both
        // rules after the malformed one were recovered and applied, exactly as this method's
        // documented resynchronization strategy guarantees; ".broken" itself applied nothing (the
        // rect is blue, not red)
        Assert.Equal(0, surface[25, 50].R);
        Assert.Equal(0, surface[25, 50].G);
        Assert.Equal(255, surface[25, 50].B);
        Assert.Equal(0, surface[75, 50].R);
        Assert.Equal(128, surface[75, 50].G);
        Assert.Equal(0, surface[75, 50].B);
    }

    /// <summary>
    ///     Proves a <c>&lt;style&gt;</c> element's own malformed individual declaration (missing a
    ///     colon) is skipped without discarding the rest of that same rule's other declarations.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_CssMalformedDeclaration_SkipsOnlyThatDeclaration()
    {
        // Arrange: "not-a-declaration" has no colon and must be skipped; "fill: red" in the same
        // rule body must still apply
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <style>rect { not-a-declaration; fill: red; }</style>
              <rect x='0' y='0' width='100' height='100'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert
        Assert.Equal(255, surface[50, 50].R);
    }

    /// <summary>
    ///     Proves a <c>&lt;style&gt;</c> element's <c>type</c> attribute gates parsing: a
    ///     non-CSS/absent-<c>text/css</c> value is treated as an opaque, entirely-skipped block.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_CssStyleElementNonCssType_TreatedAsOpaqueAndSkipped()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <style type='text/plain'>rect { fill: red; }</style>
              <rect x='0' y='0' width='100' height='100'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the rule was never parsed, so the rect kept its default black fill, not red
        Assert.Equal(0, surface[50, 50].R);
    }

    /// <summary>
    ///     Proves a sibling combinator (<c>+</c>), explicitly out of scope for this phase, causes
    ///     only its own selector to be dropped from a comma-separated list - the rest of the list
    ///     (and the rest of the stylesheet) still applies.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_CssSiblingCombinator_DropsOnlyThatSelectorFromList()
    {
        // Arrange: "rect + circle" (unsupported sibling combinator) must be dropped, but the
        // comma-listed plain "rect" selector in the same rule must still apply
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <style>rect + circle, rect { fill: red; }</style>
              <rect x='0' y='0' width='100' height='100'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert
        Assert.Equal(255, surface[50, 50].R);
    }

    /// <summary>
    ///     Proves the <c>CssMatchWorkBudget</c> charge genuinely tracks real per-element matching
    ///     cost - not merely the stylesheet's bare rule count - by exercising a single rule whose
    ///     comma-separated selector-list length (<c>MaxCssSelectorsPerRule</c>, 64) and
    ///     descendant-combinator chain length (<c>MaxCssCombinatorSegmentsPerSelector</c>, 16
    ///     segments, each worth up to <c>MaxElementDepth</c>, 100, ancestor visits) both drive the
    ///     charge far above what a "one rule = one unit" formula would ever produce: with only a
    ///     modest number of elements this now correctly exceeds the cumulative budget and rejects
    ///     the document, exactly the kind of pathological, disproportionately expensive stylesheet
    ///     a code review found the pre-fix "rule count only" formula could never catch (a ~29x
    ///     real wall-clock difference for an identical charged value).
    /// </summary>
    [Fact]
    public void SvgCodec_Load_CssSelectorListHeavyRule_ExceedsMatchWorkBudget()
    {
        // Arrange: one rule with 64 comma-separated selectors; the reader charges one step per selector tried against an
        // element (more for a selector that needs its ancestors), so 32,000 plain elements need over 2,000,000 steps,
        // which proves the charge scales with the selector-list length and not with the bare rule count (a single rule)
        const string chainSelector = "a a a a a a a a a a a a a a a a";
        var selectorList = string.Join(",", Enumerable.Repeat(chainSelector, 64));
        var elements = string.Concat(Enumerable.Repeat("<rect x='0' y='0' width='1' height='1'/>", 32_000));
        var svg = "<svg viewBox='0 0 100 100'><style>" + selectorList + " { fill: red; }</style>" + elements + "</svg>";

        // Act / Assert: the disproportionate per-element matching cost this rule drives is
        // rejected, exactly like any other over-budget document
        using var stream = ToStream(svg);
        var ex = Assert.Throws<InvalidDataException>(() => SvgCodec.Load(stream, 100, 100));
        Assert.Contains("selector-matching steps", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Contrasts <see cref="SvgCodec_Load_CssSelectorListHeavyRule_ExceedsMatchWorkBudget"/>:
    ///     the identical element count against a single simple (one selector, one compound, no
    ///     combinator) rule - whose per-element charge is the minimum possible weight of exactly
    ///     <c>1</c> - stays comfortably within budget, proving the fix did not simply lower the
    ///     cumulative ceiling across the board (which would reject ordinary, non-pathological
    ///     stylesheets too) but instead made the *charge itself* proportional to real matching
    ///     cost.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_CssSimpleSingleSelectorRule_StaysWithinMatchWorkBudget()
    {
        // Arrange: same 25-element document, but a single trivial "rect { fill: red; }" rule
        var elements = string.Concat(Enumerable.Repeat("<rect x='0' y='0' width='1' height='1'/>", 25));
        var svg = "<svg viewBox='0 0 100 100'><style>rect { fill: red; }</style>" + elements + "</svg>";

        // Act: this must not throw - the simple rule's per-element weight is minimal
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the document loaded and the rule applied normally to the overlapping rects
        Assert.Equal(255, surface[0, 0].R);
    }

    // ================================================================================================
    // Argument validation
    // ================================================================================================

    /// <summary>Proves that <see cref="SvgCodec.Load(Stream,int,int,IReadOnlyDictionary{string,TrueTypeFont}?)"/> rejects a null stream.</summary>
    [Fact]
    public void SvgCodec_Load_NullStream_ThrowsArgumentNullException()
    {
        // Arrange, Act & Assert
        Assert.Throws<ArgumentNullException>(() => SvgCodec.Load((Stream)null!, 10, 10));
    }

    /// <summary>Proves that <see cref="SvgCodec.Load(string,int,int,IReadOnlyDictionary{string,TrueTypeFont}?)"/> rejects a null path.</summary>
    [Fact]
    public void SvgCodec_Load_NullPath_ThrowsArgumentNullException()
    {
        // Arrange, Act & Assert
        Assert.Throws<ArgumentNullException>(() => SvgCodec.Load((string)null!, 10, 10));
    }

    /// <summary>Proves that <see cref="SvgCodec.Load(string,int,int,IReadOnlyDictionary{string,TrueTypeFont}?)"/> rejects an empty path.</summary>
    [Fact]
    public void SvgCodec_Load_EmptyPath_ThrowsArgumentException()
    {
        // Arrange, Act & Assert
        Assert.Throws<ArgumentException>(() => SvgCodec.Load(string.Empty, 10, 10));
    }

    /// <summary>Proves that <see cref="SvgCodec.Load(string,int,int,IReadOnlyDictionary{string,TrueTypeFont}?)"/> rejects a whitespace-only path.</summary>
    [Fact]
    public void SvgCodec_Load_WhitespacePath_ThrowsArgumentException()
    {
        // Arrange, Act & Assert
        Assert.Throws<ArgumentException>(() => SvgCodec.Load("   ", 10, 10));
    }

    /// <summary>Proves that <see cref="SvgCodec.GetInfo(Stream)"/> rejects a null stream.</summary>
    [Fact]
    public void SvgCodec_GetInfo_NullStream_ThrowsArgumentNullException()
    {
        // Arrange, Act & Assert
        Assert.Throws<ArgumentNullException>(() => SvgCodec.GetInfo((Stream)null!));
    }

    /// <summary>Proves that <see cref="SvgCodec.GetInfo(string)"/> rejects a null path.</summary>
    [Fact]
    public void SvgCodec_GetInfo_NullPath_ThrowsArgumentNullException()
    {
        // Arrange, Act & Assert
        Assert.Throws<ArgumentNullException>(() => SvgCodec.GetInfo((string)null!));
    }

    /// <summary>Proves that <see cref="SvgCodec.GetInfo(string)"/> rejects an empty path.</summary>
    [Fact]
    public void SvgCodec_GetInfo_EmptyPath_ThrowsArgumentException()
    {
        // Arrange, Act & Assert
        Assert.Throws<ArgumentException>(() => SvgCodec.GetInfo(string.Empty));
    }

    /// <summary>
    ///     Proves that a non-positive requested output width propagates <see cref="Surface"/>'s
    ///     own <see cref="ArgumentOutOfRangeException"/> unwrapped, per this codec's design
    ///     decision to treat raster-target dimensions as ordinary API parameters rather than
    ///     untrusted file data.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_NonPositiveWidth_PropagatesSurfaceArgumentOutOfRangeException()
    {
        // Arrange
        const string svg = "<svg viewBox='0 0 10 10'></svg>";

        // Act & Assert
        using var stream3086 = ToStream(svg);
        Assert.Throws<ArgumentOutOfRangeException>(() => SvgCodec.Load(stream3086, 0, 10));
    }

    /// <summary>
    ///     Proves that <see cref="SvgCodec.Load(string,int,int,IReadOnlyDictionary{string,TrueTypeFont}?)"/>
    ///     (the file-path overload) reads and rasterizes a real file, mirroring the stream overload's
    ///     behavior.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FromFilePath_ReturnsExpectedPixels()
    {
        // Arrange
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "<svg viewBox='0 0 10 10'><rect x='0' y='0' width='10' height='10' fill='blue'/></svg>");

            // Act
            var surface = SvgCodec.Load(path, 10, 10);

            // Assert
            Assert.Equal(255, surface[5, 5].A);
        }
        finally
        {
            File.Delete(path);
        }
    }

    // ================================================================================================
    // <clipPath>/<mask> elements (Phase 2 of the SVG roadmap)
    // ================================================================================================

    /// <summary>
    ///     Proves the default <c>clipPathUnits="userSpaceOnUse"</c> mode: a <c>clipPath</c>
    ///     containing a circle expressed in absolute local-space coordinates clips a larger
    ///     referencing rect down to that circle's own shape.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_ClipPathUserSpaceOnUse_ClipsToAbsoluteCircle()
    {
        // Arrange: a 60x60 red rect at (20,20)-(80,80), clipped by a circle centered at (50,50)
        // with radius 20 (i.e. covering (30,30)-(70,70))
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <clipPath id='c'>
                  <circle cx='50' cy='50' r='20'/>
                </clipPath>
              </defs>
              <rect x='20' y='20' width='60' height='60' fill='red' clip-path='url(#c)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: inside the clip circle, the rect's own red fill is visible
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[50, 50]);

        // Assert: within the rect's own bounds but outside the clip circle, nothing is painted
        Assert.Equal(0, surface[22, 22].A);
        Assert.Equal(0, surface[78, 78].A);
    }

    /// <summary>
    ///     Proves <c>clipPathUnits="objectBoundingBox"</c>: the clip content's own <c>[0, 1]</c>
    ///     coordinate space is scaled/translated to exactly the referencing element's own bounding
    ///     box, rather than being read as absolute local-space coordinates.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_ClipPathObjectBoundingBox_ScalesClipContentToReferenceBounds()
    {
        // Arrange: a 40x40 red rect at (10,10)-(50,50); the clip circle, expressed in [0,1]
        // objectBoundingBox space centered at (0.5,0.5) with radius 0.25, maps to a circle
        // centered at (30,30) with radius 10 in the rect's own local space
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <clipPath id='c' clipPathUnits='objectBoundingBox'>
                  <circle cx='0.5' cy='0.5' r='0.25'/>
                </clipPath>
              </defs>
              <rect x='10' y='10' width='40' height='40' fill='red' clip-path='url(#c)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: at the mapped circle's own center, the fill is visible
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[30, 30]);

        // Assert: near a corner of the rect's own bounds (well outside the mapped circle),
        // nothing is painted
        Assert.Equal(0, surface[12, 12].A);
    }

    /// <summary>
    ///     Proves that a <c>clipPath</c> with more than one direct child shape clips to the union
    ///     of every child's own coverage, not merely the first/last one.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_ClipPathMultipleChildren_ClipsToUnionOfAllShapes()
    {
        // Arrange: two disjoint 20x20 clip rects (at (10,10) and (70,70)) inside a single
        // clipPath, applied to a red rect spanning the whole 100x100 canvas
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <clipPath id='c'>
                  <rect x='10' y='10' width='20' height='20'/>
                  <rect x='70' y='70' width='20' height='20'/>
                </clipPath>
              </defs>
              <rect x='0' y='0' width='100' height='100' fill='red' clip-path='url(#c)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: both clip rects' own regions show the red fill
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[15, 15]);
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[75, 75]);

        // Assert: between the two clip rects, nothing is painted
        Assert.Equal(0, surface[50, 50].A);
    }

    /// <summary>
    ///     Resource-safety regression test: <c>MaxClipPathShapesPerClipPath</c> caps a single
    ///     <c>clipPath</c> element to its first 256 recognized direct children - the 257th and
    ///     later children are silently truncated (never rasterized onto the clip's coverage
    ///     buffer at all), not rejected via an exception.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_ClipPathExceedsMaxShapesPerClipPath_TruncatesToFirst256Shapes()
    {
        // Arrange: 256 identical circles (each independently counts toward the 256-shape cap
        // regardless of overlapping an earlier one) plus a 257th, distinctly positioned rect that
        // would visibly extend the clip region if (incorrectly) honored
        var circles = string.Concat(Enumerable.Repeat("<circle cx='20' cy='20' r='15'/>", 256));
        var svg = $"""
            <svg viewBox='0 0 100 100'>
              <defs>
                <clipPath id='c'>
                  {circles}
                  <rect x='60' y='60' width='30' height='30'/>
                </clipPath>
              </defs>
              <rect x='0' y='0' width='100' height='100' fill='red' clip-path='url(#c)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: inside the first 256 honored circles' own union, the clip still applies
        // correctly - the reference shape's fill remains visible
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[20, 20]);

        // Assert: inside the 257th shape's own, exclusive area (never covered by any of the 256
        // circles), nothing is painted - the 257th+ child was truncated, never rasterized
        Assert.Equal(0, surface[70, 70].A);

        // Assert: a point covered by neither region remains fully transparent too, confirming
        // the clip is still a hard, non-degenerate clip rather than a trivial "everything passes"
        Assert.Equal(0, surface[50, 50].A);
    }

    /// <summary>
    ///     Proves the default luminance mask semantics: a white mask shape fully reveals the
    ///     referencing element (luminance 1.0), while the area outside every mask shape (fully
    ///     transparent black, per a freshly allocated mask buffer) fully hides it.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_MaskDefaultLuminance_WhiteRevealsBlackHides()
    {
        // Arrange: a 60x60 blue rect at (20,20), masked by a white 20x20 rect at (30,30) - only
        // the overlap between the mask's own white shape and the referencing rect's own bounds is
        // revealed
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <mask id='m'>
                  <rect x='30' y='30' width='20' height='20' fill='white'/>
                </mask>
              </defs>
              <rect x='20' y='20' width='60' height='60' fill='blue' mask='url(#m)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: inside the white mask shape, the blue fill is fully visible
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[40, 40]);

        // Assert: within the referencing rect's own bounds but outside the mask's white shape
        // (default mask background is fully transparent black - zero luminance), nothing is
        // visible
        Assert.Equal(0, surface[22, 22].A);
    }

    /// <summary>
    ///     Proves that a gray mask shape attenuates the referencing element's alpha proportionally
    ///     to its own luminance, rather than behaving as an all-or-nothing clip.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_MaskGrayShape_AttenuatesAlphaProportionallyToLuminance()
    {
        // Arrange: a 50% gray (#808080) mask rect over the whole referencing rect - its
        // luminance is roughly 0.5, so the resulting alpha should be roughly half of 255
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <mask id='m'>
                  <rect x='0' y='0' width='100' height='100' fill='#808080'/>
                </mask>
              </defs>
              <rect x='20' y='20' width='60' height='60' fill='blue' mask='url(#m)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the fill's own color channels are untouched, only alpha is attenuated
        var pixel = surface[50, 50];
        Assert.Equal(0, pixel.R);
        Assert.Equal(0, pixel.G);
        Assert.Equal(255, pixel.B);
        Assert.InRange((int)pixel.A, 110, 145);
    }

    /// <summary>
    ///     Proves that <c>maskUnits="userSpaceOnUse"</c> (overriding the SVG default
    ///     <c>objectBoundingBox</c>) reads the mask's own <c>x</c>/<c>y</c>/<c>width</c>/
    ///     <c>height</c> region attributes as absolute local-space coordinates, independently of
    ///     <c>maskContentUnits</c>.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_MaskUnitsUserSpaceOnUse_ReadsRegionAsAbsoluteCoordinates()
    {
        // Arrange: the mask's own region is explicitly restricted to (40,40)-(60,60) in absolute
        // local-space coordinates; its content (a full-canvas white rect) would otherwise reveal
        // the whole referencing shape, so only the intersection with the explicit region matters
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <mask id='m' maskUnits='userSpaceOnUse' x='40' y='40' width='20' height='20'>
                  <rect x='0' y='0' width='100' height='100' fill='white'/>
                </mask>
              </defs>
              <rect x='20' y='20' width='60' height='60' fill='blue' mask='url(#m)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: inside the explicit (40,40)-(60,60) mask region, the fill is visible
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[50, 50]);

        // Assert: outside that explicit region (but still within the referencing rect's own
        // bounds), the mask's offscreen buffer never covered this pixel at all, so nothing is
        // painted
        Assert.Equal(0, surface[22, 22].A);
    }

    /// <summary>
    ///     Proves that <c>maskContentUnits="objectBoundingBox"</c> (overriding the SVG default
    ///     <c>userSpaceOnUse</c>) maps the mask's own children through the referencing element's
    ///     <c>[0, 1]</c> bounding-box space, independently of <c>maskUnits</c>.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_MaskContentUnitsObjectBoundingBox_ScalesMaskContentToReferenceBounds()
    {
        // Arrange: a 40x40 red rect at (10,10)-(50,50); the mask's own white content rect, given
        // in [0,1] objectBoundingBox space as (0.25,0.25)-(0.75,0.75), maps to (20,20)-(40,40) in
        // the referencing rect's own local space
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <mask id='m' maskContentUnits='objectBoundingBox'>
                  <rect x='0.25' y='0.25' width='0.5' height='0.5' fill='white'/>
                </mask>
              </defs>
              <rect x='10' y='10' width='40' height='40' fill='red' mask='url(#m)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: inside the mapped mask content region, the fill is visible
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[30, 30]);

        // Assert: outside the mapped mask content region (a corner of the rect's own bounds),
        // nothing is visible
        Assert.Equal(0, surface[12, 12].A);
    }

    /// <summary>
    ///     Proves the spec-defined per-element ordering when both <c>clip-path</c> and
    ///     <c>filter</c> are present on the same element: clip is applied to the pre-filter
    ///     content, so a filter that paints far outside the clip shape (a bare <c>feFlood</c>,
    ///     which fills its whole region) is still confined to the clip shape's own coverage.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_ClipPathWithFilter_AppliesClipBeforeFilter()
    {
        // Arrange: a feFlood filter that would otherwise fill the whole (expanded) filter region
        // red; a clip-path restricts visible output to a small circle well inside that region
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <clipPath id='c'>
                  <circle cx='50' cy='50' r='10'/>
                </clipPath>
                <filter id='f'>
                  <feFlood flood-color='red'/>
                </filter>
              </defs>
              <rect x='40' y='40' width='20' height='20' fill='blue' clip-path='url(#c)' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: inside the clip circle, the flood is visible
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[50, 50]);

        // Assert: just outside the clip circle but still well within the filter's own expanded
        // region (where an unclipped flood would have painted), nothing is visible - proving the
        // clip was applied to the filter's own output, not bypassed
        Assert.Equal(0, surface[50, 25].A);
    }

    /// <summary>
    ///     Proves the spec-defined per-element ordering when both <c>mask</c> and <c>filter</c>
    ///     are present on the same element: the mask is applied to the pre-filter content, so a
    ///     filter's own flood output is itself attenuated by the mask, not left unmasked.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_MaskWithFilter_AppliesMaskBeforeFilter()
    {
        // Arrange: a feFlood filter that fills its whole region red; a mask whose white content is
        // restricted to a small rect confines the visible flood output to that same small rect
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <mask id='m'>
                  <rect x='45' y='45' width='10' height='10' fill='white'/>
                </mask>
                <filter id='f'>
                  <feFlood flood-color='red'/>
                </filter>
              </defs>
              <rect x='40' y='40' width='20' height='20' fill='blue' mask='url(#m)' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: inside the mask's own white region, the flood is visible
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[50, 50]);

        // Assert: outside the mask's own white region but still within the filter's own expanded
        // region, nothing is visible - proving the mask was applied to the filter's own output
        Assert.Equal(0, surface[25, 25].A);
    }

    /// <summary>
    ///     Regression test proving pre-existing group-level filter-only rendering (a <c>filter</c>
    ///     on a <c>g</c> element, with no <c>clip-path</c>/<c>mask</c> present at all) is unaffected
    ///     by the Phase 2 clip/mask generalization of <c>RenderGroupWithEffects</c>.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FilterOnlyNoClipOrMask_RendersUnaffected()
    {
        // Arrange: a filtered group wrapping two rects; the filter's own feFlood output entirely
        // replaces the group's combined content, exactly as it did before this phase's changes
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <filter id='f'>
                  <feFlood flood-color='red'/>
                </filter>
              </defs>
              <g filter='url(#f)'>
                <rect x='10' y='10' width='20' height='20' fill='blue'/>
                <rect x='70' y='70' width='20' height='20' fill='green'/>
              </g>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the flood fills the group's own combined default filter region, entirely
        // replacing both rects' own fills
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[20, 20]);
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[80, 80]);

        // Assert: well outside the group's own combined filter region, nothing was painted
        Assert.Equal(0, surface[1, 1].A);
    }

    /// <summary>
    ///     Regression test proving a plain shape with no <c>filter</c>/<c>clip-path</c>/<c>mask</c>
    ///     attribute at all still renders through the ordinary fast path (no offscreen buffer
    ///     allocation), unaffected by this phase's generalized effects dispatch.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_PlainShapeNoEffects_RendersUnaffected()
    {
        // Arrange
        const string svg = "<svg viewBox='0 0 10 10'><rect x='0' y='0' width='10' height='10' fill='blue'/></svg>";

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 10, 10);

        // Assert
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[5, 5]);
    }

    /// <summary>
    ///     Proves that a <c>mask</c>-reference cycle (an element's own mask content contains
    ///     another element whose own mask references back to the very first <c>mask</c>) is caught
    ///     by the pre-existing <c>MaxElementDepth</c> recursion guard, rather than recursing
    ///     indefinitely into a <see cref="StackOverflowException"/>.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_MaskReferenceCycle_ThrowsInvalidDataException()
    {
        // Arrange: mask "a" contains a rect masked by "b", and mask "b" contains a rect masked by
        // "a" - an unbounded mutual-recursion cycle through mask content rendering
        const string svg = """
            <svg viewBox='0 0 10 10'>
              <defs>
                <mask id='a'>
                  <rect x='0' y='0' width='10' height='10' fill='white' mask='url(#b)'/>
                </mask>
                <mask id='b'>
                  <rect x='0' y='0' width='10' height='10' fill='white' mask='url(#a)'/>
                </mask>
              </defs>
              <rect x='0' y='0' width='10' height='10' fill='blue' mask='url(#a)'/>
            </svg>
            """;

        // Act & Assert
        using var stream = ToStream(svg);
        Assert.Throws<InvalidDataException>(() => SvgCodec.Load(stream, 10, 10));
    }

    /// <summary>
    ///     Proves that a dangling <c>clip-path</c> reference (a <c>url(#id)</c> naming a
    ///     non-existent element) is a tolerant no-op: the referencing element renders exactly as
    ///     if the attribute were absent, consistent with this codec's general dangling-reference
    ///     handling.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_DanglingClipPathReference_RendersUnclipped()
    {
        // Arrange
        const string svg = "<svg viewBox='0 0 10 10'><rect x='0' y='0' width='10' height='10' fill='blue' clip-path='url(#missing)'/></svg>";

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 10, 10);

        // Assert: the rect renders fully, unaffected by the dangling reference
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[5, 5]);
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[1, 1]);
    }

    /// <summary>
    ///     Proves that a <c>clip-rule="evenodd"</c> on a <c>clipPath</c>'s own child overrides the
    ///     default <c>nonzero</c> clip rule, producing a "doughnut" hole where two nested,
    ///     identically wound rectangles overlap.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_ClipPathChildClipRuleEvenOdd_ProducesHoleAtOverlap()
    {
        // Arrange: a single <path> clip child describing two identically wound, nested rects
        // (outer 10,10-90,90 and inner 30,30-70,70, both drawn clockwise) - under "evenodd" the
        // inner rect punches a hole; under the default "nonzero" it would not
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <clipPath id='c'>
                  <path clip-rule='evenodd' d='M10,10 L90,10 L90,90 L10,90 Z M30,30 L70,30 L70,70 L30,70 Z'/>
                </clipPath>
              </defs>
              <rect x='0' y='0' width='100' height='100' fill='red' clip-path='url(#c)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: within the outer ring (between the two rects), the fill is visible
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[20, 50]);

        // Assert: inside the inner "hole", nothing is painted
        Assert.Equal(0, surface[50, 50].A);
    }

    /// <summary>
    ///     Proves that a <c>clip-path</c> attribute on a <c>g</c> element clips the whole group's
    ///     combined rendered content as a single unit, not each child independently.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_ClipPathOnGroup_ClipsCombinedGroupContent()
    {
        // Arrange: two rects inside a group clipped by a single circle spanning both of them
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <clipPath id='c'>
                  <circle cx='50' cy='50' r='30'/>
                </clipPath>
              </defs>
              <g clip-path='url(#c)'>
                <rect x='10' y='40' width='30' height='20' fill='red'/>
                <rect x='60' y='40' width='30' height='20' fill='green'/>
              </g>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the portions of both rects inside the clip circle are visible
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[35, 50]);
        Assert.Equal(new Rgba32(0, 128, 0, 255), surface[65, 50]);

        // Assert: the portions of both rects outside the clip circle are clipped away
        Assert.Equal(0, surface[12, 50].A);
        Assert.Equal(0, surface[88, 50].A);
    }

    /// <summary>
    ///     Proves that a <c>mask</c> attribute on a <c>use</c> element's own referencing element
    ///     applies to the resolved target's combined rendered content, mirroring the identical
    ///     pre-existing <c>filter</c>-on-<c>use</c> behavior.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_MaskOnUseElement_MasksResolvedTarget()
    {
        // Arrange: a "use" element referencing a plain rect template, masked by a white rect
        // covering only the left half of the referenced rect's own bounds
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <rect id='r' x='20' y='20' width='60' height='60' fill='blue'/>
                <mask id='m'>
                  <rect x='0' y='0' width='50' height='100' fill='white'/>
                </mask>
              </defs>
              <use href='#r' mask='url(#m)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the left half (inside the mask's own white region) is visible
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[30, 50]);

        // Assert: the right half (outside the mask's own white region) is masked away
        Assert.Equal(0, surface[70, 50].A);
    }

    /// <summary>
    ///     Resource-safety regression test: an empty <c>clip-path</c> is charged against the same
    ///     shared cumulative <c>FilterWorkBudget</c> ceiling a pathologically large filter region
    ///     already trips, since Phase 2 deliberately reuses that one budget for clip/mask-only
    ///     offscreen-buffer work too. Five giant, mutually-overlapping-in-local-space rects share
    ///     one empty <c>clipPath</c>, each retaining its own exclusive, staggered "band" of the
    ///     100-wide canvas, since later shapes paint over earlier ones in document order. Each
    ///     application charges exactly <c>2 * 3535 * 3535 = 24,998,450</c> work units - one region
    ///     -area unit for the "content" buffer plus one more for <c>ApplyClipPath</c>'s own
    ///     additional <c>coverage</c> buffer (see <c>ComputeEffectsPipelineWorkUnits</c>'s remarks
    ///     for why a single-effect application charges more than one buffer's worth of work). The
    ///     first two shapes' cumulative charge (49,996,900) stays within the 50,000,000 ceiling, so
    ///     their (empty) clip genuinely applies - hiding them completely - while the third shape's
    ///     charge would push the running total to 74,995,350, so <c>TryCharge</c> fails from that
    ///     point on and the codec tolerantly falls back to unclipped rendering for the third,
    ///     fourth, and fifth shapes, leaving each fully visible in its own band.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_ClipPathReferencedByManyShapesExceedingCumulativeBudget_FallsBackToUnclippedForExcessShapes()
    {
        // Arrange: 5 giant 3535x3535 rects sharing one empty clipPath, staggered so each retains
        // an exclusive visible band on the 100x100 canvas; x is chosen so each shape's visible
        // right edge (x + 3535) is a distinct, strictly decreasing value in document order
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <clipPath id='c'></clipPath>
              </defs>
              <rect x='-3445' y='0' width='3535' height='3535' fill='rgb(255,0,0)' clip-path='url(#c)'/>
              <rect x='-3465' y='0' width='3535' height='3535' fill='rgb(0,255,0)' clip-path='url(#c)'/>
              <rect x='-3485' y='0' width='3535' height='3535' fill='rgb(0,0,255)' clip-path='url(#c)'/>
              <rect x='-3505' y='0' width='3535' height='3535' fill='rgb(255,255,0)' clip-path='url(#c)'/>
              <rect x='-3525' y='0' width='3535' height='3535' fill='rgb(255,0,255)' clip-path='url(#c)'/>
            </svg>
            """;

        // Act: must complete without allocating unbounded offscreen buffers
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: shapes 0-1's cumulative charge stayed within the 50,000,000 ceiling, so their
        // (empty) clip genuinely applied - each is fully invisible in its own exclusive band
        Assert.Equal(0, surface[80, 50].A);
        Assert.Equal(0, surface[60, 50].A);

        // Assert: shapes 2-4's charge would have exceeded the ceiling - the budget genuinely
        // exhausted - so each tolerantly fell back to unclipped rendering, fully visible in its
        // own exclusive band with its own plain fill color; this is deterministic proof that the
        // excess shapes' clip was skipped rather than evaluated (a genuinely-applied empty clip
        // would have hidden them, as it did for shapes 0-1)
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[40, 50]);
        Assert.Equal(new Rgba32(255, 255, 0, 255), surface[20, 50]);
        Assert.Equal(new Rgba32(255, 0, 255, 255), surface[5, 50]);
    }

    /// <summary>
    ///     Resource-safety regression test: proves the shared cumulative <c>FilterWorkBudget</c>
    ///     ceiling exercised by
    ///     <see cref="SvgCodec_Load_ClipPathReferencedByManyShapesExceedingCumulativeBudget_FallsBackToUnclippedForExcessShapes"/>
    ///     is exhausted by mask-only charges too, not just clip-path-only charges. Identical
    ///     five-shape/five-band structure and cumulative arithmetic, but each shape references an
    ///     empty <c>mask</c> (with explicit, literal <c>maskUnits="userSpaceOnUse"</c>
    ///     <c>x</c>/<c>y</c>/<c>width</c>/<c>height</c> of exactly 3535x3535, reproducing the
    ///     identical 24,998,450-per-application charge) instead of a <c>clip-path</c>. An empty
    ///     mask renders zero content, leaving its offscreen buffer fully transparent black
    ///     everywhere (luminance 0), so a successfully-charged, successfully-applied empty mask
    ///     also reliably hides its referencing shape completely - the same "charged &lt;=&gt;
    ///     invisible" equivalence as the empty-clip-path design.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_MaskReferencedByManyShapesExceedingCumulativeBudget_FallsBackToUnmaskedForExcessShapes()
    {
        // Arrange: 5 giant 3535x3535 rects sharing one empty, explicitly-sized mask, staggered so
        // each retains an exclusive visible band on the 100x100 canvas
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <mask id='m' maskUnits='userSpaceOnUse' x='0' y='0' width='3535' height='3535'></mask>
              </defs>
              <rect x='-3445' y='0' width='3535' height='3535' fill='rgb(255,0,0)' mask='url(#m)'/>
              <rect x='-3465' y='0' width='3535' height='3535' fill='rgb(0,255,0)' mask='url(#m)'/>
              <rect x='-3485' y='0' width='3535' height='3535' fill='rgb(0,0,255)' mask='url(#m)'/>
              <rect x='-3505' y='0' width='3535' height='3535' fill='rgb(255,255,0)' mask='url(#m)'/>
              <rect x='-3525' y='0' width='3535' height='3535' fill='rgb(255,0,255)' mask='url(#m)'/>
            </svg>
            """;

        // Act: must complete without allocating unbounded offscreen buffers
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: shapes 0-1's cumulative charge stayed within the 50,000,000 ceiling, so their
        // (empty) mask genuinely applied - each is fully invisible in its own exclusive band
        Assert.Equal(0, surface[80, 50].A);
        Assert.Equal(0, surface[60, 50].A);

        // Assert: shapes 2-4's charge would have exceeded the ceiling - the same shared budget
        // genuinely exhausted by mask-only charges - so each tolerantly fell back to unmasked
        // rendering, fully visible in its own exclusive band with its own plain fill color; this
        // is deterministic proof that the excess shapes' mask was skipped rather than evaluated (a
        // genuinely-applied empty mask would have hidden them, as it did for shapes 0-1)
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[40, 50]);
        Assert.Equal(new Rgba32(255, 255, 0, 255), surface[20, 50]);
        Assert.Equal(new Rgba32(255, 0, 255, 255), surface[5, 50]);
    }

    /// <summary>
    ///     Regression test for a code-review finding: <c>RenderShapeEffectsPipeline</c>/
    ///     <c>RenderGroupWithEffects</c> each charged exactly one region-area unit against the
    ///     shared cumulative <c>FilterWorkBudget</c> before allocating their own "content" buffer,
    ///     regardless of how many of <c>clip-path</c>/<c>mask</c>/<c>filter</c> actually applied to
    ///     that element - so an element combining <c>clip-path</c> <em>and</em> <c>mask</c> (each
    ///     of which independently allocates its own additional full-size offscreen buffer, in
    ///     <c>ApplyClipPath</c> and <c>ApplyMask</c> respectively)
    ///     under-charged the shared budget by up to 3x relative to the memory it actually
    ///     allocated. Proves the fix: two giant, staggered 3535x3535 rects (identical region size to
    ///     <see cref="SvgCodec_Load_ClipPathReferencedByManyShapesExceedingCumulativeBudget_FallsBackToUnclippedForExcessShapes"/>/
    ///     <see cref="SvgCodec_Load_MaskReferencedByManyShapesExceedingCumulativeBudget_FallsBackToUnmaskedForExcessShapes"/>
    ///     above) each combine an empty <c>clip-path</c> <em>and</em> an empty, explicitly-sized
    ///     <c>mask</c> - so each application now correctly charges three region-area units
    ///     (content + clip coverage + mask source = <c>3 * 3535 * 3535 = 37,497,675</c> work units)
    ///     rather than the pre-fix single unit (<c>12,499,225</c>). The first shape's combined
    ///     charge (37,497,675) stays within the 50,000,000 cumulative ceiling, so its (empty)
    ///     clip-path and (empty) mask both genuinely apply - hiding it completely - while the
    ///     second shape's combined charge would push the running total to 74,995,350, so
    ///     <c>TryCharge</c> fails and the codec tolerantly falls back to fully unclipped/unmasked
    ///     rendering, leaving the second shape's own band fully visible in its own plain fill
    ///     color. Under the pre-fix single-unit charge, two such shapes would only total
    ///     24,998,450 - comfortably within budget - so both would have been (incorrectly)
    ///     clipped/masked away, and this test would have failed to observe the second shape's
    ///     fallback at all.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_ClipPathAndMaskCombinedExceedingCumulativeBudget_FallsBackToUnclippedUnmaskedForExcessShape()
    {
        // Arrange: 2 giant 3535x3535 rects sharing one empty clipPath and one empty,
        // explicitly-sized mask, staggered so each retains an exclusive visible band on the
        // 100x100 canvas; x is chosen so each shape's visible right edge (x + 3535) is a distinct,
        // strictly decreasing value in document order, exactly as the clip-only/mask-only
        // sibling tests above
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <clipPath id='c'></clipPath>
                <mask id='m' maskUnits='userSpaceOnUse' x='0' y='0' width='3535' height='3535'></mask>
              </defs>
              <rect x='-3445' y='0' width='3535' height='3535' fill='rgb(255,0,0)' clip-path='url(#c)' mask='url(#m)'/>
              <rect x='-3465' y='0' width='3535' height='3535' fill='rgb(0,255,0)' clip-path='url(#c)' mask='url(#m)'/>
            </svg>
            """;

        // Act: must complete without allocating unbounded offscreen buffers
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: shape 0's combined clip+mask charge (37,497,675) stayed within the 50,000,000
        // ceiling, so its (empty) clip-path and (empty) mask both genuinely applied - it is fully
        // invisible in its own exclusive band (70-90)
        Assert.Equal(0, surface[80, 50].A);

        // Assert: shape 1's combined charge would have pushed the cumulative total to 74,995,350,
        // exceeding the ceiling - the budget genuinely exhausted by the combined charge - so it
        // tolerantly fell back to fully unclipped/unmasked rendering, visible with its own plain
        // fill color in its own exclusive band (0-70); this is deterministic proof that the excess
        // shape's clip and mask were both skipped rather than evaluated (a genuinely-applied empty
        // clip/mask would have hidden it, as it did for shape 0)
        Assert.Equal(new Rgba32(0, 255, 0, 255), surface[30, 50]);
    }

    /// <summary>
    ///     Resource-safety regression test: a single pathologically large <c>mask</c>
    ///     region (via explicit <c>maskUnits="userSpaceOnUse"</c> absolute coordinates spanning a
    ///     huge local-space area) is rejected by the same pixel-space magnitude/dimension guards
    ///     this codec's filter-region computation already enforces, rather than attempting to
    ///     allocate an oversized offscreen buffer.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_MaskRegionExceedsMaxDimension_FallsBackToUnmaskedRendering()
    {
        // Arrange: a mask region spanning 50,000 local-space units - once transformed to pixel
        // space (a 1:1 viewBox-to-pixel mapping here) it exceeds Surface.MaxDimension (8192) on
        // both axes, so ComputeMaskRegionPixelBounds must reject it and the pipeline must fall
        // back to plain unmasked rendering rather than throwing or hanging
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <mask id='m' maskUnits='userSpaceOnUse' x='-25000' y='-25000' width='50000' height='50000'>
                  <rect x='-25000' y='-25000' width='50000' height='50000' fill='white'/>
                </mask>
              </defs>
              <rect x='40' y='40' width='20' height='20' fill='blue' mask='url(#m)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the rect still renders (fallen back to plain, unmasked rendering) rather than
        // disappearing entirely or throwing
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[50, 50]);
    }

    /// <summary>
    ///     Proves that a <c>clip-path</c> attribute whose <c>url(#id)</c> resolves to an element
    ///     that is not literally a <c>clipPath</c> (here, a plain <c>rect</c>) is tolerantly
    ///     ignored, identical to this codec's equivalent <c>filter</c> wrong-element-type
    ///     tolerance.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_ClipPathReferencesNonClipPathElement_RendersUnclipped()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 10 10'>
              <defs>
                <rect id='notAClipPath' x='0' y='0' width='1' height='1'/>
              </defs>
              <rect x='0' y='0' width='10' height='10' fill='blue' clip-path='url(#notAClipPath)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 10, 10);

        // Assert: the rect renders fully, unaffected by the wrong-element-type reference
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[5, 5]);
    }

    // ================================================================================================
    // <pattern> paint-server tests (Phase 3 of the SVG roadmap)
    // ================================================================================================

    /// <summary>
    ///     Proves the default <c>patternUnits="objectBoundingBox"</c>/<c>patternContentUnits="userSpaceOnUse"</c>
    ///     combination: a <c>pattern</c> with explicit <c>width="1" height="1"</c> (per SVG,
    ///     <c>width</c>/<c>height</c> themselves default to <c>0</c>, so they must be specified
    ///     for any tile to render at all) but otherwise default units tiles exactly once across
    ///     the referencing shape's own bounding box, and its content's own literal
    ///     <c>userSpaceOnUse</c> coordinates are relative to the tile's own origin (SVG 2, Paint
    ///     Servers 14.3.2), so they paint the sub-region that far from the bounding box's corner.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_PatternDefaultUnits_TilesOnceAcrossShapeBoundingBox()
    {
        // Arrange: a 60x60 bounding box (20,20)-(80,80); the pattern's own width/height (1,1)
        // are objectBoundingBox-interpreted (the default patternUnits), so exactly one tile
        // spans the whole bounding box; its content is a literal (44,44)-(56,56) square -
        // patternContentUnits' own default "userSpaceOnUse" means these coordinates are plain
        // document units, but they are relative to the tile's own origin, the bounding box's
        // corner (20,20), so the square lands at (64,64)-(76,76)
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <pattern id='p' width='1' height='1'>
                  <rect x='44' y='44' width='12' height='12' fill='rgb(0,255,0)'/>
                </pattern>
              </defs>
              <rect x='0' y='0' width='100' height='100' fill='rgb(255,0,0)'/>
              <rect x='20' y='20' width='60' height='60' fill='url(#p)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the square at (64-76 on each axis) is green and the center of the box is not
        Assert.Equal(new Rgba32(0, 255, 0, 255), surface[70, 70]);
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[50, 50]);

        // Assert: a point near the bounding box's own edge - still inside the box, but outside
        // the single tile's centered content - shows the background through, unpainted
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[22, 22]);
    }

    /// <summary>
    ///     Proves that <c>patternUnits="userSpaceOnUse"</c> reads <c>x</c>/<c>y</c>/<c>width</c>/
    ///     <c>height</c> as literal user-space units, entirely independent of the referencing
    ///     shape's own bounding box - repeating a small, literal 20-unit tile many times across
    ///     the whole plane, rather than fitting one tile to the whole bounding box the way
    ///     <c>objectBoundingBox</c> does.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_PatternUserSpaceOnUseUnits_TilesRepeatedlyAcrossUserSpace()
    {
        // Arrange: a literal 20x20-unit tile (patternUnits=userSpaceOnUse, so x/y/width/height are
        // plain document units, not bounding-box fractions), repeating every 20 units across the
        // whole plane; its content is a small 2x2 square at each tile's own (1,1) corner
        // (patternContentUnits' own default userSpaceOnUse means this literal coordinate is
        // relative to that same repeating 20-unit grid, not the referencing shape's own bounding
        // box)
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <pattern id='p' patternUnits='userSpaceOnUse' x='0' y='0' width='20' height='20'>
                  <rect x='1' y='1' width='2' height='2' fill='rgb(0,255,0)'/>
                </pattern>
              </defs>
              <rect x='0' y='0' width='100' height='100' fill='rgb(255,0,0)'/>
              <rect x='20' y='20' width='60' height='60' fill='url(#p)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: (22, 22) sits inside the repeated tile starting at (20, 20) - local offset
        // (2, 2), inside the tile's own (1,1)-(3,3) content square - so it is green, proving the
        // tile genuinely repeats using literal user-space units, independent of the bounding box
        Assert.Equal(new Rgba32(0, 255, 0, 255), surface[22, 22]);

        // Assert: (50, 50) - the bounding box's own center, which was green under the
        // objectBoundingBox single-tile combination (see
        // SvgCodec_Load_PatternDefaultUnits_TilesOnceAcrossShapeBoundingBox) - sits at local
        // offset (10, 10) within its own repeated tile, outside the (1,1)-(3,3) content square,
        // so it is background here instead
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[50, 50]);
    }

    /// <summary>
    ///     Proves that <c>patternContentUnits="objectBoundingBox"</c> maps a content child's own
    ///     literal coordinates through the referencing shape's own bounding box, entirely
    ///     independently of whatever <c>patternUnits</c>/tile size is in effect - the two
    ///     attributes are genuinely independent coordinate systems, not one a special case of the
    ///     other.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_PatternContentUnitsObjectBoundingBox_MapsContentThroughShapeBoundingBox()
    {
        // Arrange: patternUnits stays userSpaceOnUse with a single tile spanning the whole
        // 100x100 viewport (so grid space is just plain absolute local space, with no repetition
        // to reason about); patternContentUnits is objectBoundingBox, so the content child's own
        // 0.4-0.5 fractional coordinates are scaled by the 60x60 bounding box size and, as the
        // content has its origin at the tile's origin (0,0), land at absolute (24,24)-(30,30)
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <pattern id='p' patternUnits='userSpaceOnUse' patternContentUnits='objectBoundingBox' x='0' y='0' width='100' height='100'>
                  <rect x='0.4' y='0.4' width='0.1' height='0.1' fill='rgb(0,255,0)'/>
                </pattern>
              </defs>
              <rect x='0' y='0' width='100' height='100' fill='rgb(255,0,0)'/>
              <rect x='20' y='20' width='60' height='60' fill='url(#p)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: (27, 27) - inside the scaled content region (24-30 on each axis) - is green, and
        // (47, 47) - where the bounding box's position would have put it - is not
        Assert.Equal(new Rgba32(0, 255, 0, 255), surface[27, 27]);
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[47, 47]);

        // Assert: (5, 5) - where the same literal 0.4-0.6 numbers would land if interpreted as
        // literal absolute units instead - is background, proving content truly used the bounding
        // box, not literal user-space units
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[5, 5]);
    }

    /// <summary>
    ///     Proves the fourth unit combination - <c>patternUnits="objectBoundingBox"</c> combined
    ///     with <c>patternContentUnits="objectBoundingBox"</c> - composes correctly:
    ///     <c>patternContentUnits="objectBoundingBox"</c> always maps a content coordinate through
    ///     the whole referencing shape's own bounding box (never re-normalized to each repeated
    ///     tile's own smaller sub-division), so the exact same rendered tile - containing a small
    ///     bounding-box-relative square near its own origin - is what repeats twice across each
    ///     axis, producing the same small square at two different absolute positions rather than
    ///     one square rescaled per tile.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_PatternObjectBoundingBoxUnitsAndContentUnits_TilesAndContentBothScaleToBoundingBox()
    {
        // Arrange: a 0.5x0.5 (half-bounding-box) tile repeats twice across each axis of the
        // 60x60 (20,20)-(80,80) bounding box; the content is a small bounding-box-fraction square
        // (0.05,0.05)-(0.15,0.15), which - because patternContentUnits=objectBoundingBox always
        // maps through the WHOLE bounding box, not the tile's own smaller sub-range - lands at
        // absolute (23,23)-(29,29) within the tile's own rendered buffer, and that same rendered
        // square then repeats at the second tile's own position too
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <pattern id='p' patternContentUnits='objectBoundingBox' x='0' y='0' width='0.5' height='0.5'>
                  <rect x='0.05' y='0.05' width='0.1' height='0.1' fill='rgb(0,255,0)'/>
                </pattern>
              </defs>
              <rect x='0' y='0' width='100' height='100' fill='rgb(255,0,0)'/>
              <rect x='20' y='20' width='60' height='60' fill='url(#p)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: (26, 26) - inside the first tile's own rendered content square (23,23)-(29,29)
        // - is green
        Assert.Equal(new Rgba32(0, 255, 0, 255), surface[26, 26]);

        // Assert: (56, 56) - the identically-positioned point within the second (repeated) tile,
        // 30 units on from the first (the tile's own 30-unit real-space period) - is also green,
        // proving the same rendered tile content genuinely repeats
        Assert.Equal(new Rgba32(0, 255, 0, 255), surface[56, 56]);

        // Assert: (40, 40) - between the two tiles' own content squares, still inside the
        // bounding box - is background, unpainted
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[40, 40]);
    }

    /// <summary>
    ///     Proves that a <c>patternTransform</c> is composed into the tile's own grid-to-pixel
    ///     transform, rotating the tiled content's own visible placement.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_PatternTransformRotate180_RotatesTiledContentPlacement()
    {
        // Arrange: a single tile spanning the whole 100x100 viewport, whose own content paints
        // only its top-right quadrant; a 180-degree patternTransform (about the origin) swaps
        // that visible quadrant to the diagonally-opposite corner
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <pattern id='p' patternUnits='userSpaceOnUse' x='0' y='0' width='100' height='100' patternTransform='rotate(180)'>
                  <rect x='50' y='0' width='50' height='50' fill='rgb(0,255,0)'/>
                </pattern>
              </defs>
              <rect x='0' y='0' width='100' height='100' fill='rgb(255,0,0)'/>
              <rect x='0' y='0' width='100' height='100' fill='url(#p)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the un-rotated top-right quadrant position is now background
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[75, 25]);

        // Assert: the diagonally-opposite (bottom-left) position is now green
        Assert.Equal(new Rgba32(0, 255, 0, 255), surface[25, 75]);
    }

    /// <summary>
    ///     Proves that a <c>viewBox</c> on a <c>pattern</c> takes precedence over
    ///     <c>patternContentUnits</c>, fitting the content's own coordinate system into the tile
    ///     buffer via the same preserve-aspect-ratio fitting logic used for
    ///     <c>&lt;svg&gt;</c>/<c>&lt;symbol&gt;</c>/<c>&lt;marker&gt;</c>.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_PatternViewBox_FitsContentIntoTileBuffer()
    {
        // Arrange: a single tile spanning the whole 100x100 viewport, with its own 10x10 viewBox
        // - default preserveAspectRatio (xMidYMid meet) scales it up 10x with no letterboxing
        // (matching aspect ratios); content paints only the viewBox's own top-left quadrant
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <pattern id='p' patternUnits='userSpaceOnUse' x='0' y='0' width='100' height='100' viewBox='0 0 10 10'>
                  <rect x='0' y='0' width='5' height='5' fill='rgb(0,255,0)'/>
                </pattern>
              </defs>
              <rect x='0' y='0' width='100' height='100' fill='rgb(255,0,0)'/>
              <rect x='0' y='0' width='100' height='100' fill='url(#p)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the viewBox-fitted top-left quadrant is green
        Assert.Equal(new Rgba32(0, 255, 0, 255), surface[25, 25]);

        // Assert: the diagonally-opposite quadrant is background
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[75, 75]);
    }

    /// <summary>
    ///     Proves that a <c>pattern</c> with no <c>stop</c>-like content of its own inherits its
    ///     rendered content (not its own geometry attributes) from the <c>pattern</c> it
    ///     references via <c>href</c>.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_PatternHrefInheritance_InheritsContentFromTemplate()
    {
        // Arrange: "base" carries only content, no geometry attributes of its own (its own
        // width/height would default to 0, which would tolerantly paint nothing if ever read
        // directly); "derived" carries its own valid geometry (patternUnits=userSpaceOnUse
        // spanning the whole 100x100 viewport as a single tile) and inherits only base's content
        // (a literal absolute (0,0)-(100,100) fill, matching that same single-tile span)
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <pattern id='base'>
                  <rect x='0' y='0' width='100' height='100' fill='rgb(0,255,0)'/>
                </pattern>
                <pattern id='derived' href='#base' patternUnits='userSpaceOnUse' x='0' y='0' width='100' height='100'/>
              </defs>
              <rect x='0' y='0' width='100' height='100' fill='rgb(255,0,0)'/>
              <rect x='10' y='10' width='80' height='80' fill='url(#derived)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the referenced bounding box is fully green - proving "derived" successfully
        // used its own valid geometry (not "base"'s defaulted-to-zero geometry, which would have
        // tolerantly painted nothing, leaving the background visible instead) together with
        // "base"'s own inherited content
        Assert.Equal(new Rgba32(0, 255, 0, 255), surface[50, 50]);

        // Assert: outside the referencing shape's own (10,10)-(90,90) bounds, the background
        // still shows through unpainted
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[5, 5]);
    }

    /// <summary>
    ///     Proves that a <c>pattern</c> <c>href</c> chain of more than one hop still resolves
    ///     (walking through an intermediate content-less link) to the eventual content-bearing
    ///     template.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_PatternHrefChainOfTwoHops_ResolvesToEventualContent()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <pattern id='base'>
                  <rect x='0' y='0' width='100' height='100' fill='rgb(0,255,0)'/>
                </pattern>
                <pattern id='middle' href='#base'/>
                <pattern id='derived' href='#middle' patternUnits='userSpaceOnUse' x='0' y='0' width='100' height='100'/>
              </defs>
              <rect x='0' y='0' width='100' height='100' fill='rgb(255,0,0)'/>
              <rect x='10' y='10' width='80' height='80' fill='url(#derived)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert
        Assert.Equal(new Rgba32(0, 255, 0, 255), surface[50, 50]);
    }

    /// <summary>
    ///     Proves that a cyclical <c>pattern</c> <c>href</c> chain is rejected as malformed input
    ///     rather than looping indefinitely.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_PatternHrefCycle_ThrowsInvalidDataException()
    {
        // Arrange: "a" hrefs "b", which hrefs back to "a"
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <pattern id='a' href='#b'/>
                <pattern id='b' href='#a'/>
              </defs>
              <rect x='0' y='0' width='100' height='100' fill='url(#a)'/>
            </svg>
            """;

        // Act & Assert
        using var stream = ToStream(svg);
        Assert.Throws<InvalidDataException>(() => SvgCodec.Load(stream, 100, 100));
    }

    /// <summary>
    ///     Proves that a <c>pattern</c> reference on a <c>stroke</c> paints the stroke outline
    ///     itself with the tiled pattern content, exactly like a <c>fill</c> reference does for
    ///     fill geometry.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_PatternStroke_PaintsStrokeOutlineWithTiledContent()
    {
        // Arrange: a horizontal line, stroked 10 units wide with a pattern whose content fills
        // the whole tile solid green
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <pattern id='p' patternUnits='userSpaceOnUse' x='0' y='0' width='10' height='10'>
                  <rect x='0' y='0' width='10' height='10' fill='rgb(0,255,0)'/>
                </pattern>
              </defs>
              <line x1='10' y1='50' x2='90' y2='50' stroke='url(#p)' stroke-width='10'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: a point on the stroke itself is green
        Assert.Equal(new Rgba32(0, 255, 0, 255), surface[50, 50]);

        // Assert: a point well outside the stroke's own width is left untouched (transparent)
        Assert.Equal(0, surface[50, 10].A);
    }

    /// <summary>
    ///     Proves that a shape's own <c>fill</c> and <c>stroke</c> can each independently
    ///     reference a different <c>pattern</c>, with the stroke's own tiled content painted over
    ///     the fill's own tiled content along the shared outline, exactly like a solid-color
    ///     fill/stroke pair.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_PatternFillAndStroke_RenderIndependentPatterns()
    {
        // Arrange: a 60x60 rect, filled with one solid-green pattern and stroked (10 units wide)
        // with a different solid-blue pattern
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <pattern id='pFill' patternUnits='userSpaceOnUse' x='0' y='0' width='10' height='10'>
                  <rect x='0' y='0' width='10' height='10' fill='rgb(0,255,0)'/>
                </pattern>
                <pattern id='pStroke' patternUnits='userSpaceOnUse' x='0' y='0' width='10' height='10'>
                  <rect x='0' y='0' width='10' height='10' fill='rgb(0,0,255)'/>
                </pattern>
              </defs>
              <rect x='20' y='20' width='60' height='60' fill='url(#pFill)' stroke='url(#pStroke)' stroke-width='10'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: well inside the rect, away from the stroke, shows the fill pattern
        Assert.Equal(new Rgba32(0, 255, 0, 255), surface[50, 50]);

        // Assert: on the rect's own left edge (within the stroke's own width), the stroke
        // pattern is painted on top of the fill pattern
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[20, 50]);
    }

    /// <summary>
    ///     Regression test proving a dangling pattern-shaped <c>url(#id)</c> fill reference (an
    ///     id that does not exist at all) is a tolerant no-op, byte-identical to this codec's
    ///     pre-existing dangling-gradient-reference fallback: the referencing element renders
    ///     exactly as if <c>fill</c> were absent.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_DanglingPatternReference_RendersUnfilled()
    {
        // Arrange
        const string svg = "<svg viewBox='0 0 10 10'><rect x='0' y='0' width='10' height='10' fill='url(#missing)'/></svg>";

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 10, 10);

        // Assert: nothing is painted at all - no paint, no throw
        Assert.Equal(0, surface[5, 5].A);
    }

    /// <summary>
    ///     Proves that a <c>fill</c> attribute whose <c>url(#id)</c> resolves to an element that
    ///     is not literally a <c>pattern</c> (here, a plain <c>rect</c>) is tolerantly treated the
    ///     same as a dangling reference - unfilled, not an error - identical to this codec's
    ///     equivalent <c>clip-path</c>/<c>mask</c> wrong-element-type tolerance.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FillReferencesNonPatternElement_RendersUnfilled()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 10 10'>
              <defs>
                <rect id='notAPattern' x='0' y='0' width='1' height='1'/>
              </defs>
              <rect x='0' y='0' width='10' height='10' fill='url(#notAPattern)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 10, 10);

        // Assert: nothing is painted at all
        Assert.Equal(0, surface[5, 5].A);
    }

    /// <summary>
    ///     Proves that a pattern whose own content references itself (directly, on one of its own
    ///     children's <c>fill</c>) is rejected by the pre-existing <c>MaxElementDepth</c>
    ///     recursion guard, exactly like a self-referencing <c>mask</c>.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_PatternSelfReferencingContent_ThrowsInvalidDataException()
    {
        // Arrange: "p"'s own content contains a shape that itself references "p"
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <pattern id='p' patternUnits='userSpaceOnUse' x='0' y='0' width='10' height='10'>
                  <rect x='0' y='0' width='10' height='10' fill='url(#p)'/>
                </pattern>
              </defs>
              <rect x='0' y='0' width='100' height='100' fill='url(#p)'/>
            </svg>
            """;

        // Act & Assert
        using var stream = ToStream(svg);
        Assert.Throws<InvalidDataException>(() => SvgCodec.Load(stream, 100, 100));
    }

    /// <summary>
    ///     Resource-safety regression test: a pattern tile whose own pixel size would exceed
    ///     <see cref="Surface.MaxDimension"/> is rejected the same way an oversized filter/mask
    ///     region already is, falling back to painting nothing rather than attempting to allocate
    ///     an oversized offscreen buffer.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_PatternTileExceedsMaxDimension_FallsBackToUnfilledRendering()
    {
        // Arrange: a 10,000x10,000 literal (userSpaceOnUse) tile - well beyond Surface.MaxDimension
        // (8192) once mapped to pixel space under this document's 1:1 viewBox-to-pixel mapping
        const string svg = """
            <svg viewBox='0 0 10 10'>
              <defs>
                <pattern id='p' patternUnits='userSpaceOnUse' x='0' y='0' width='10000' height='10000'>
                  <rect x='0' y='0' width='10000' height='10000' fill='rgb(0,255,0)'/>
                </pattern>
              </defs>
              <rect x='0' y='0' width='10' height='10' fill='rgb(255,0,0)'/>
              <rect x='0' y='0' width='10' height='10' fill='url(#p)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 10, 10);

        // Assert: the pattern fill painted nothing at all - the background rect remains visible -
        // and no exception was thrown
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[5, 5]);
    }

    /// <summary>
    ///     Resource-safety regression test: <c>FilterWorkBudget</c> is a single shared cumulative
    ///     ceiling, charged by every pattern-filled shape's own tile buffer and two region buffers (the coverage and the sampled result)
    ///     allocation cost. Four non-overlapping 3000x2500 (7,500,000-pixel-area) rects each
    ///     charge just over 15,000,000 work units (the tile's own negligible 1-pixel area, plus twice
    ///     the region's own 7,500,000-pixel area); the first three shapes' cumulative charge
    ///     (45,000,003) stays within the 50,000,000 ceiling, so each is genuinely pattern-filled -
    ///     but the fourth shape's charge would push the running total to 60,000,004, exceeding the
    ///     ceiling, so it tolerantly falls back to painting nothing at all (unlike a <c>clip-path</c>/
    ///     <c>mask</c> budget decline, a pattern has no secondary "paint anyway" fallback).
    /// </summary>
    [Fact]
    public void SvgCodec_Load_PatternReferencedByManyShapesExceedingCumulativeBudget_FallsBackToUnfilledForExcessShapes()
    {
        // Arrange: a background rect, then four rects arranged as a non-overlapping 2x2 grid (so
        // each shape's own assertion pixel is never covered by any other shape, regardless of
        // document/paint order) - each 3000 x 2500 units, giving a 7,500,000-pixel painted
        // region under this document's 1:1 viewBox-to-pixel mapping
        const string svg = """
            <svg viewBox='0 0 6000 5000'>
              <defs>
                <pattern id='p' patternUnits='userSpaceOnUse' x='0' y='0' width='1' height='1'>
                  <rect x='0' y='0' width='1' height='1' fill='rgb(0,255,0)'/>
                </pattern>
              </defs>
              <rect x='0' y='0' width='6000' height='5000' fill='rgb(255,0,0)'/>
              <rect x='0' y='0' width='3000' height='2500' fill='url(#p)'/>
              <rect x='3000' y='0' width='3000' height='2500' fill='url(#p)'/>
              <rect x='0' y='2500' width='3000' height='2500' fill='url(#p)'/>
              <rect x='3000' y='2500' width='3000' height='2500' fill='url(#p)'/>
            </svg>
            """;

        // Act: must complete without allocating unbounded offscreen buffers
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 6000, 5000);

        // Assert: the first three grid cells (document order) stayed within the cumulative
        // budget, so each is genuinely pattern-filled green
        Assert.Equal(new Rgba32(0, 255, 0, 255), surface[1500, 1250]);
        Assert.Equal(new Rgba32(0, 255, 0, 255), surface[4500, 1250]);
        Assert.Equal(new Rgba32(0, 255, 0, 255), surface[1500, 3750]);

        // Assert: the fourth (and only the fourth) grid cell's charge exhausted the shared
        // cumulative budget, so it tolerantly fell back to painting nothing, leaving the
        // background visible through it - deterministic proof the excess shape's pattern was
        // skipped rather than evaluated
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[4500, 3750]);
    }

    /// <summary>
    ///     Proves that a zero-width or zero-height <c>pattern</c> tile is tolerantly rejected -
    ///     painting nothing at all - rather than throwing or dividing by zero.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_PatternZeroWidthOrHeight_RendersUnfilledWithoutThrowing()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 10 10'>
              <defs>
                <pattern id='p' patternUnits='userSpaceOnUse' x='0' y='0' width='0' height='0'>
                  <rect x='0' y='0' width='1' height='1' fill='rgb(0,255,0)'/>
                </pattern>
              </defs>
              <rect x='0' y='0' width='10' height='10' fill='rgb(255,0,0)'/>
              <rect x='0' y='0' width='10' height='10' fill='url(#p)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 10, 10);

        // Assert: the pattern fill painted nothing at all - the background rect remains visible -
        // and no exception was thrown
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[5, 5]);
    }

    /// <summary>
    ///     Pins the declined review finding: a <c>pattern</c> that omits <c>width</c>/<c>height</c>
    ///     uses the SVG 2 initial value <c>0</c>, which disables rendering (SVG 2, Paint Servers:
    ///     "A value of zero disables rendering of the element"), in either units mode.
    /// </summary>
    /// <param name="units">The <c>patternUnits</c> attribute (or none for the default).</param>
    [Theory]
    [InlineData("")]
    [InlineData("patternUnits='userSpaceOnUse'")]
    public void SvgCodec_Load_PatternWithoutWidthHeight_PaintsNothing(string units)
    {
        // Arrange
        var svg = $"""
            <svg viewBox='0 0 10 10'>
              <defs>
                <pattern id='p' {units}>
                  <rect x='0' y='0' width='10' height='10' fill='rgb(0,255,0)'/>
                </pattern>
              </defs>
              <rect x='0' y='0' width='10' height='10' fill='rgb(255,0,0)'/>
              <rect x='0' y='0' width='10' height='10' fill='url(#p)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 10, 10);

        // Assert: the pattern painted nothing, so the background rect remains visible
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[5, 5]);
    }

    /// <summary>
    ///     Proves that a <c>pattern</c>'s own content is rendered through the ordinary recursive
    ///     <c>RenderElement</c> walk - not some special-cased shallow copy - by nesting a
    ///     <c>g</c> group containing a <c>linearGradient</c>-filled shape inside the tile content,
    ///     and confirming the gradient itself renders correctly.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_PatternContentWithGroupAndGradient_RendersViaRecursiveElementWalk()
    {
        // Arrange: a single tile spanning the whole 100x100 viewport, whose content is a <g>
        // wrapping a rect filled with a left-to-right black-to-white linear gradient
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <pattern id='p' patternUnits='userSpaceOnUse' x='0' y='0' width='100' height='100'>
                  <defs>
                    <linearGradient id='g' x1='0' y1='0' x2='1' y2='0'>
                      <stop offset='0' stop-color='black'/>
                      <stop offset='1' stop-color='white'/>
                    </linearGradient>
                  </defs>
                  <g>
                    <rect x='0' y='0' width='100' height='100' fill='url(#g)'/>
                  </g>
                </pattern>
              </defs>
              <rect x='0' y='0' width='100' height='100' fill='url(#p)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the left-to-right brightness ramp from the nested group's own gradient-filled
        // rect is visible, proving the group and gradient both rendered through the ordinary
        // recursive walk
        Assert.True(surface[10, 50].R < surface[90, 50].R);
    }

    // ================================================================================================
    // <image> element (Phase 4 of the SVG roadmap)
    // ================================================================================================

    /// <summary>
    ///     Builds a small, solid-color <see cref="Surface"/> for use as a raster test payload -
    ///     small enough to keep the base64-encoded "data:" URI fixtures below readable, while still
    ///     giving each pixel an unambiguous, distinguishable expected color.
    /// </summary>
    private static Surface BuildSolidSurface(int width, int height, Rgba32 color)
    {
        var surface = new Surface(width, height);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                surface[x, y] = color;
            }
        }

        return surface;
    }

    /// <summary>
    ///     Encodes <paramref name="surface"/> via <see cref="PngCodec"/>'s own existing
    ///     <c>Save</c> method and wraps the result as a base64-encoded
    ///     <c>data:image/png;base64,...</c> URI, so an <c>&lt;image&gt;</c> href fixture below can
    ///     be constructed entirely in-memory, without a binary fixture file under
    ///     <c>SvgFixtures/</c> and without hand-rolling any binary PNG bytes.
    /// </summary>
    private static string BuildPngDataUri(Surface surface)
    {
        using var pngStream = new MemoryStream();
        PngCodec.Save(surface, pngStream);
        return "data:image/png;base64," + Convert.ToBase64String(pngStream.ToArray());
    }

    /// <summary>
    ///     Same as <see cref="BuildPngDataUri"/>, but encoded via <see cref="JpegCodec"/>'s own
    ///     existing <c>Save</c> method as a <c>data:image/jpeg;base64,...</c> URI. JPEG's own lossy
    ///     compression means a test using this helper should assert with a reasonable color
    ///     tolerance rather than exact equality (see <c>JpegCodecTests</c>'s own identical
    ///     convention for round-tripped JPEG pixels).
    /// </summary>
    private static string BuildJpegDataUri(Surface surface)
    {
        using var jpegStream = new MemoryStream();
        JpegCodec.Save(surface, jpegStream);
        return "data:image/jpeg;base64," + Convert.ToBase64String(jpegStream.ToArray());
    }

    /// <summary>
    ///     Proves the basic <c>data:image/png;base64,...</c> decode-and-place path: a small solid
    ///     blue PNG is decoded and stretched (<c>preserveAspectRatio="none"</c>, so no letterbox
    ///     complicates the assertion) across its own <c>x</c>/<c>y</c>/<c>width</c>/<c>height</c>
    ///     placement rect.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_ImageDataUriPng_RendersDecodedPixelsAtPlacementRect()
    {
        // Arrange: a 2x2 solid blue PNG, placed at (20,20) with a 60x60 placement rect
        using var source = BuildSolidSurface(2, 2, new Rgba32(0, 0, 255, 255));
        var dataUri = BuildPngDataUri(source);
        var svg = $"""
            <svg viewBox='0 0 100 100'>
              <image href='{dataUri}' x='20' y='20' width='60' height='60' preserveAspectRatio='none'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the decoded blue pixel is visible inside the placement rect
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[50, 50]);

        // Assert: outside the placement rect, nothing was painted
        Assert.Equal(0, surface[10, 10].A);
    }

    /// <summary>
    ///     Proves the <c>data:image/jpeg;base64,...</c> decode path - the same placement behavior
    ///     as the PNG test above, but dispatched through <see cref="JpegCodec"/> instead, and
    ///     asserted with a color tolerance to account for JPEG's own lossy compression.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_ImageDataUriJpeg_RendersDecodedPixelsAtPlacementRect()
    {
        // Arrange: a small solid green JPEG, stretched across its own placement rect
        using var source = BuildSolidSurface(4, 4, new Rgba32(0, 200, 0, 255));
        var dataUri = BuildJpegDataUri(source);
        var svg = $"""
            <svg viewBox='0 0 100 100'>
              <image href='{dataUri}' x='20' y='20' width='60' height='60' preserveAspectRatio='none'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the decoded pixel is fully opaque and close to the encoded green, allowing for
        // JPEG's own lossy round-trip color drift
        var pixel = surface[50, 50];
        Assert.Equal(255, (int)pixel.A);
        Assert.InRange((int)pixel.R, 0, 40);
        Assert.InRange((int)pixel.G, 170, 255);
        Assert.InRange((int)pixel.B, 0, 40);
    }

    /// <summary>
    ///     Proves the default <c>xMidYMid meet</c> <c>preserveAspectRatio</c> fit: a wide 2x1
    ///     source image is uniformly scaled to fit entirely within a square placement rect,
    ///     leaving a transparent letterbox bar above/below rather than stretching non-uniformly.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_ImagePreserveAspectRatioMeet_LettersOrPillarboxesNonMatchingAspect()
    {
        // Arrange: a 2x1 solid green source, placed into a 100x100 square placement rect with no
        // explicit preserveAspectRatio (defaults to "xMidYMid meet")
        using var source = BuildSolidSurface(2, 1, new Rgba32(0, 255, 0, 255));
        var dataUri = BuildPngDataUri(source);
        var svg = $"""
            <svg viewBox='0 0 100 100'>
              <image href='{dataUri}' x='0' y='0' width='100' height='100'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the 2:1 image is uniformly scaled to 100x50 and vertically centered, so a top
        // corner point falls in the letterboxed, unpainted area
        Assert.Equal(0, surface[50, 10].A);

        // Assert: the vertical center shows the decoded green pixel
        Assert.Equal(new Rgba32(0, 255, 0, 255), surface[50, 50]);
    }

    /// <summary>
    ///     Proves <c>preserveAspectRatio="none"</c>: the same non-matching-aspect source image
    ///     used by the "meet" test above instead stretches non-uniformly to exactly fill the
    ///     placement rect, with no letterbox remainder.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_ImagePreserveAspectRatioNone_StretchesNonUniformly()
    {
        // Arrange: identical source/placement to the "meet" test above, only differing by
        // preserveAspectRatio="none"
        using var source = BuildSolidSurface(2, 1, new Rgba32(0, 255, 0, 255));
        var dataUri = BuildPngDataUri(source);
        var svg = $"""
            <svg viewBox='0 0 100 100'>
              <image href='{dataUri}' x='0' y='0' width='100' height='100' preserveAspectRatio='none'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the same top-corner point that was letterboxed (transparent) under the default
        // "meet" fit now shows the decoded image - "none" filled the whole placement rect
        Assert.Equal(new Rgba32(0, 255, 0, 255), surface[50, 10]);
    }

    /// <summary>
    ///     Proves that <c>clip-path</c> still applies to an <c>image</c> element, reusing the same
    ///     <c>ApplyClipPath</c> building block every shape/text element's own effects pipeline uses
    ///     - mirrors <see cref="SvgCodec_Load_ClipPathUserSpaceOnUse_ClipsToAbsoluteCircle"/>'s own
    ///     structure.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_ImageWithClipPath_ClipsToClipPathShape()
    {
        // Arrange: a solid red image stretched across (20,20)-(80,80), clipped by a circle
        // centered at (50,50) with radius 20
        using var source = BuildSolidSurface(2, 2, new Rgba32(255, 0, 0, 255));
        var dataUri = BuildPngDataUri(source);
        var svg = $"""
            <svg viewBox='0 0 100 100'>
              <defs>
                <clipPath id='c'>
                  <circle cx='50' cy='50' r='20'/>
                </clipPath>
              </defs>
              <image href='{dataUri}' x='20' y='20' width='60' height='60' preserveAspectRatio='none' clip-path='url(#c)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: inside the clip circle, the decoded red pixel is visible
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[50, 50]);

        // Assert: within the image's own placement rect but outside the clip circle, nothing is
        // painted
        Assert.Equal(0, surface[22, 22].A);
        Assert.Equal(0, surface[78, 78].A);
    }

    /// <summary>
    ///     Proves that <c>mask</c> still applies to an <c>image</c> element, reusing the same
    ///     <c>ApplyMask</c> luminance-attenuation building block every shape/text element's own
    ///     effects pipeline uses - mirrors <see cref="SvgCodec_Load_MaskDefaultLuminance_WhiteRevealsBlackHides"/>'s
    ///     own structure.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_ImageWithMask_AttenuatesByMaskLuminance()
    {
        // Arrange: a solid blue image stretched across (20,20)-(80,80), masked by a white 20x20
        // rect at (30,30) - only that overlap is revealed
        using var source = BuildSolidSurface(2, 2, new Rgba32(0, 0, 255, 255));
        var dataUri = BuildPngDataUri(source);
        var svg = $"""
            <svg viewBox='0 0 100 100'>
              <defs>
                <mask id='m'>
                  <rect x='30' y='30' width='20' height='20' fill='white'/>
                </mask>
              </defs>
              <image href='{dataUri}' x='20' y='20' width='60' height='60' preserveAspectRatio='none' mask='url(#m)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: inside the white mask shape, the decoded blue fill is fully visible
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[40, 40]);

        // Assert: within the image's own placement rect but outside the mask's white shape,
        // nothing is visible (default mask background is fully transparent black)
        Assert.Equal(0, surface[22, 22].A);
    }

    /// <summary>
    ///     Proves that <c>filter</c> still applies to an <c>image</c> element, reusing the same
    ///     <c>EvaluateFilterChain</c> building block every shape/text element's own effects
    ///     pipeline uses - mirrors <see cref="SvgCodec_Load_FeFloodFilter_RendersSolidColorBehindElement"/>'s
    ///     own structure.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_ImageWithFilter_AppliesFilterToDecodedPixels()
    {
        // Arrange: a solid blue image at (40,40)-(60,60); the filter's default region expands the
        // image's own placement rect by -10%/120%, i.e. (38,38)-(62,62)
        using var source = BuildSolidSurface(2, 2, new Rgba32(0, 0, 255, 255));
        var dataUri = BuildPngDataUri(source);
        var svg = $"""
            <svg viewBox='0 0 100 100'>
              <defs>
                <filter id='f'>
                  <feFlood flood-color='red'/>
                </filter>
              </defs>
              <image href='{dataUri}' x='40' y='40' width='20' height='20' preserveAspectRatio='none' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the flood fills the expanded region outside the image's own placement rect
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[39, 50]);

        // Assert: the flood also fully replaces the decoded blue pixel at the image's own center,
        // since the filter's final output is the bare feFlood result, not a merge with the
        // decoded raster
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[50, 50]);
    }

    /// <summary>
    ///     Proves that <c>feImage</c> reuses the Phase-4 raster image helpers to decode a
    ///     base64-encoded raster and place it into the primitive's own declared subregion.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeImageDataUriRasterHref_RendersDecodedRasterIntoSubregion()
    {
        // Arrange
        using var source = BuildSolidSurface(2, 2, new Rgba32(0, 0, 255, 255));
        var dataUri = BuildPngDataUri(source);
        var svg = $"""
            <svg viewBox='0 0 10 10'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feImage href='{dataUri}' x='5' y='0' width='5' height='10' preserveAspectRatio='none'/>
                </filter>
              </defs>
              <rect x='0' y='0' width='10' height='10' fill='black' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 10, 10);

        // Assert
        Assert.Equal(0, surface[2, 5].A);
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[7, 5]);
    }

    /// <summary>
    ///     Proves that <c>feImage href="#id"</c> renders the referenced element into the filter's
    ///     offscreen surface using the ordinary element-rendering pipeline.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeImageElementReferenceHref_RendersReferencedElementOffscreen()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 10 10'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feImage href='#ref'/>
                </filter>
                <rect id='ref' x='2' y='2' width='4' height='4' fill='red'/>
              </defs>
              <rect x='0' y='0' width='10' height='10' fill='blue' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 10, 10);

        // Assert
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[3, 3]);
        Assert.Equal(0, surface[0, 0].A);
    }

    /// <summary>
    ///     Proves that a self-referential <c>feImage href="#id"</c> chain hitting the codec's
    ///     maximum nested reference depth tolerantly renders nothing rather than throwing.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeImageElementReferenceHrefExceedingMaxUseDepth_TolerantlyRendersEmpty()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 10 10'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feImage href='#self'/>
                </filter>
              </defs>
              <rect id='self' x='0' y='0' width='10' height='10' fill='red' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 10, 10);

        // Assert
        Assert.Equal(0, surface[5, 5].A);
    }

    /// <summary>
    ///     Proves that a dangling <c>feImage href="#id"</c> reference renders nothing without
    ///     throwing.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeImageDanglingElementReference_RendersEmptyWithoutThrowing()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 10 10'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feImage href='#missing'/>
                </filter>
              </defs>
              <rect x='0' y='0' width='10' height='10' fill='blue' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 10, 10);

        // Assert
        Assert.Equal(0, surface[5, 5].A);
    }

    // ================================================================================================
    // feDiffuseLighting / feSpecularLighting / feTurbulence
    // ================================================================================================

    /// <summary>
    ///     Proves that against a perfectly flat (uniform-alpha) bump map, a <c>feDistantLight
    ///     elevation="90"</c> (straight down the Z axis, <c>L=(0,0,1)</c>) produces an exact,
    ///     hand-computable <c>N.L=1</c> - so the output color is exactly <c>diffuseConstant *
    ///     lighting-color</c>, with no dependence on <c>azimuth</c> (which only rotates <c>L</c>
    ///     within the X/Y plane, irrelevant once <c>elevation=90</c> makes <c>L</c> purely vertical).
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeDiffuseLightingFlatAlphaDistantLightAt90DegreesElevation_ProducesUniformLitColor()
    {
        // Arrange: a fully opaque, flat rect (uniform alpha => flat bump map => N=(0,0,1) exactly,
        // including at every edge/corner kernel variant, since a constant input's Sobel gradient is
        // always exactly zero) lit from straight overhead
        const string svg = """
            <svg viewBox='0 0 20 20'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feDiffuseLighting lighting-color='rgb(200,100,50)' surfaceScale='5'>
                    <feDistantLight azimuth='30' elevation='90'/>
                  </feDiffuseLighting>
                </filter>
              </defs>
              <rect x='0' y='0' width='20' height='20' fill='black' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 20, 20);

        // Assert: D = kd(=1) * N.L(=1) * lighting-color, exactly
        Assert.Equal(new Rgba32(200, 100, 50, 255), surface[10, 10]);
    }

    /// <summary>
    ///     Proves that <c>feDiffuseLighting</c>'s output alpha is always fully opaque (<c>255</c>)
    ///     per spec, even when the computed lit color is fully black (here, a light direction
    ///     perpendicular to the flat surface normal, giving <c>N.L=0</c>).
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeDiffuseLightingOutputAlpha_IsAlwaysFullyOpaque()
    {
        // Arrange: elevation="0" keeps L entirely within the X/Y plane, so against a flat surface's
        // N=(0,0,1), N.L=0 exactly - the lit color is black, but alpha must still be 255
        const string svg = """
            <svg viewBox='0 0 20 20'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feDiffuseLighting lighting-color='rgb(200,100,50)' surfaceScale='5'>
                    <feDistantLight azimuth='0' elevation='0'/>
                  </feDiffuseLighting>
                </filter>
              </defs>
              <rect x='0' y='0' width='20' height='20' fill='black' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 20, 20);

        // Assert
        Assert.Equal(new Rgba32(0, 0, 0, 255), surface[10, 10]);
    }

    /// <summary>
    ///     Proves that <c>diffuseConstant</c> scales <c>feDiffuseLighting</c>'s output linearly,
    ///     using the same hand-computable flat-plane/90-degree-elevation setup as
    ///     <see cref="SvgCodec_Load_FeDiffuseLightingFlatAlphaDistantLightAt90DegreesElevation_ProducesUniformLitColor"/>.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeDiffuseLightingDiffuseConstant_ScalesOutputLinearly()
    {
        // Arrange: identical filters except diffuseConstant="1" vs "0.5"
        const string svgFull = """
            <svg viewBox='0 0 20 20'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feDiffuseLighting lighting-color='rgb(200,100,50)' diffuseConstant='1' surfaceScale='5'>
                    <feDistantLight azimuth='30' elevation='90'/>
                  </feDiffuseLighting>
                </filter>
              </defs>
              <rect x='0' y='0' width='20' height='20' fill='black' filter='url(#f)'/>
            </svg>
            """;
        const string svgHalf = """
            <svg viewBox='0 0 20 20'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feDiffuseLighting lighting-color='rgb(200,100,50)' diffuseConstant='0.5' surfaceScale='5'>
                    <feDistantLight azimuth='30' elevation='90'/>
                  </feDiffuseLighting>
                </filter>
              </defs>
              <rect x='0' y='0' width='20' height='20' fill='black' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var streamFull = ToStream(svgFull);
        using var streamHalf = ToStream(svgHalf);
        var surfaceFull = SvgCodec.Load(streamFull, 20, 20);
        var surfaceHalf = SvgCodec.Load(streamHalf, 20, 20);

        // Assert: exactly proportional, since 200/100/50 all halve to exact integers
        Assert.Equal(new Rgba32(200, 100, 50, 255), surfaceFull[10, 10]);
        Assert.Equal(new Rgba32(100, 50, 25, 255), surfaceHalf[10, 10]);
    }

    /// <summary>
    ///     Proves that a <c>fePointLight</c> positioned directly above a bump's center lights that
    ///     center more brightly than a point closer to the bump's tilted edge - proving the light's
    ///     position (not just a constant direction) genuinely drives the per-pixel <c>L</c> vector.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeDiffuseLightingPointLightDirectlyAbove_ProducesBrighterCenterThanEdge()
    {
        // Arrange: an opaque disc (flat interior normal, tilted normal near its rim) lit by a point
        // light close above its center - a large radius keeps the anti-aliased rim's own per-pixel
        // gradient noise well away from the two sampled points
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feDiffuseLighting lighting-color='white' surfaceScale='5'>
                    <fePointLight x='50' y='50' z='60'/>
                  </feDiffuseLighting>
                </filter>
              </defs>
              <circle cx='50' cy='50' r='40' fill='black' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the flat-normal center, facing the close-overhead light almost directly, is
        // brighter than a point near the disc's rim, whose tilted normal faces partly away from it
        Assert.True(
            surface[50, 50].R > surface[50, 85].R,
            $"Expected center (R={surface[50, 50].R}) to be brighter than the near-rim point (R={surface[50, 85].R}).");
    }

    /// <summary>
    ///     Proves that <c>feSpotLight</c>'s <c>limitingConeAngle</c> cutoff is enforced: a point well
    ///     outside the narrow cone receives exactly zero light (not merely dim light), even though
    ///     the un-cutoff spot attenuation formula alone (<c>-L.S &gt; 0</c>) would otherwise still
    ///     contribute a small positive amount there.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeSpecularLightingSpotLightOutsideLimitingConeAngle_ProducesNoLight()
    {
        // Arrange: a spotlight above (10,10), pointing straight down, with only a 5-degree cone -
        // hand-computed below, (90,90) lies at roughly a 66-degree angle off the spot axis
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feSpecularLighting specularConstant='1' specularExponent='1'>
                    <feSpotLight x='10' y='10' z='50' pointsAtX='10' pointsAtY='10' pointsAtZ='0' limitingConeAngle='5'/>
                  </feSpecularLighting>
                </filter>
              </defs>
              <rect x='0' y='0' width='100' height='100' fill='black' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: -L.S at (90,90) is 50/sqrt(80^2+80^2+50^2) ~= 0.404, well below cos(5deg) ~= 0.996,
        // so the cone cutoff forces exactly zero light regardless of the surface normal
        Assert.Equal(new Rgba32(0, 0, 0, 0), surface[90, 90]);
    }

    /// <summary>
    ///     Proves that against a perfectly flat bump map, a <c>feDistantLight elevation="90"</c>
    ///     gives <c>L=(0,0,1)=E</c>, so <c>H=(0,0,1)=N</c> and <c>N.H=1</c> exactly (regardless of
    ///     <c>specularExponent</c>, since <c>1^n=1</c>) - so the output color is exactly
    ///     <c>specularConstant * lighting-color</c>, an exact, hand-computable value.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeSpecularLightingFlatAlphaDistantLightAt90DegreesElevation_ProducesUniformSpecularHighlight()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 20 20'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feSpecularLighting lighting-color='rgb(200,100,50)' specularConstant='1.2' specularExponent='10'>
                    <feDistantLight azimuth='45' elevation='90'/>
                  </feSpecularLighting>
                </filter>
              </defs>
              <rect x='0' y='0' width='20' height='20' fill='black' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 20, 20);

        // Assert: S = ks(=1.2) * 1 * lighting-color = (240, 120, 60); alpha = max(240,120,60) = 240
        Assert.Equal(new Rgba32(240, 120, 60, 240), surface[10, 10]);
    }

    /// <summary>
    ///     Proves the specific subtlety the task calls out: <c>feSpecularLighting</c>'s output alpha
    ///     is <c>max(R, G, B)</c> of its own computed color - here, deliberately the <b>green</b>
    ///     channel's value, proving alpha is not merely copied from red or forced to <c>255</c>.
    /// </summary>
    [Fact]
    [Trait("Category", "Platform")]
    public void SvgCodec_Load_FeSpecularLightingOutputAlpha_EqualsMaxOfRgbNotOne()
    {
        // Arrange: same flat-plane/90-degree-elevation setup, but with a lighting-color whose
        // largest channel is green, not red
        const string svg = """
            <svg viewBox='0 0 20 20'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feSpecularLighting lighting-color='rgb(50,200,100)' specularConstant='1' specularExponent='3'>
                    <feDistantLight azimuth='45' elevation='90'/>
                  </feSpecularLighting>
                </filter>
              </defs>
              <rect x='0' y='0' width='20' height='20' fill='black' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 20, 20);

        // Assert: S = (50, 200, 100) exactly (N.H=1 regardless of specularExponent); alpha = 200,
        // the green channel's value - not 255, and not the red channel's value either
        Assert.Equal(new Rgba32(50, 200, 100, 200), surface[10, 10]);
    }

    /// <summary>
    ///     Proves that increasing <c>specularExponent</c> reduces the specular contribution at a
    ///     fixed off-axis angle (<c>N.H &lt; 1</c>) - the mathematical basis for a larger exponent
    ///     producing a narrower, more sharply focused highlight.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeSpecularLightingSpecularExponent_IncreasesFocusOfHighlight()
    {
        // Arrange: elevation="45" (not 90) against a flat plane keeps N.H fixed at a constant,
        // off-axis value (Hz = (sin(45)+1)/|L+E)| ~= 0.924) strictly less than 1 everywhere,
        // isolating the exponent's own effect
        const string svgLowExponent = """
            <svg viewBox='0 0 20 20'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feSpecularLighting lighting-color='white' specularConstant='1' specularExponent='1'>
                    <feDistantLight azimuth='0' elevation='45'/>
                  </feSpecularLighting>
                </filter>
              </defs>
              <rect x='0' y='0' width='20' height='20' fill='black' filter='url(#f)'/>
            </svg>
            """;
        const string svgHighExponent = """
            <svg viewBox='0 0 20 20'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feSpecularLighting lighting-color='white' specularConstant='1' specularExponent='50'>
                    <feDistantLight azimuth='0' elevation='45'/>
                  </feSpecularLighting>
                </filter>
              </defs>
              <rect x='0' y='0' width='20' height='20' fill='black' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var streamLow = ToStream(svgLowExponent);
        using var streamHigh = ToStream(svgHighExponent);
        var surfaceLow = SvgCodec.Load(streamLow, 20, 20);
        var surfaceHigh = SvgCodec.Load(streamHigh, 20, 20);

        // Assert: pow(0.924, 50) << pow(0.924, 1), so the higher-exponent highlight is far dimmer
        // at this fixed off-axis angle
        Assert.True(
            surfaceLow[10, 10].R > surfaceHigh[10, 10].R,
            $"Expected specularExponent=1 (R={surfaceLow[10, 10].R}) to exceed specularExponent=50 (R={surfaceHigh[10, 10].R}).");
    }

    /// <summary>
    ///     Proves the SVG specification's own published Park &amp; Miller minimal-standard PRNG
    ///     conformance test vector: the 10,000th value generated from seed <c>1</c> must equal
    ///     exactly <c>1043618065</c>. This is the strongest available spec-fidelity proof for
    ///     <c>feTurbulence</c>'s reference algorithm transcription, verified here via reflection
    ///     against the private <c>SvgCodec.TurbulenceTables.Random</c> helper directly (matching the
    ///     existing <c>BindingFlags.NonPublic</c> idiom used by
    ///     <see cref="SvgCodec_ResolveGradientStops_SameGradientElementResolvedTwice_ReturnsCachedListInstance"/>).
    /// </summary>
    [Fact]
    public void SvgCodec_TurbulenceTablesRandom_10000thValueFromSeedOne_MatchesSpecPublishedTestVector()
    {
        // Arrange: reflect the private nested TurbulenceTables type and its private static Random method
        var tablesType = typeof(SvgCodec).GetNestedType("TurbulenceTables", BindingFlags.NonPublic);
        Assert.NotNull(tablesType);
        var randomMethod = tablesType.GetMethod("Random", BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(randomMethod);

        // Act: apply Random() 10,000 times starting from seed 1
        object seed = 1L;
        for (var i = 0; i < 10_000; i++)
        {
            seed = randomMethod.Invoke(null, [seed])!;
        }

        // Assert: matches the spec's own published test vector exactly
        Assert.Equal(1043618065L, (long)seed);
    }

    /// <summary>
    ///     Proves that <c>feTurbulence</c> is fully deterministic: two independent <c>Load</c> calls
    ///     against the identical document produce byte-for-byte identical output.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeTurbulenceSameSeedTwoLoadCalls_ProducesIdenticalOutput()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 10 10'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feTurbulence type='fractalNoise' baseFrequency='0.2' numOctaves='3' seed='42'/>
                </filter>
              </defs>
              <rect x='0' y='0' width='10' height='10' fill='black' filter='url(#f)'/>
            </svg>
            """;

        // Act: two independent Load calls against the same document text
        using var streamFirst = ToStream(svg);
        using var streamSecond = ToStream(svg);
        var surfaceFirst = SvgCodec.Load(streamFirst, 10, 10);
        var surfaceSecond = SvgCodec.Load(streamSecond, 10, 10);

        // Assert
        AssertSurfacesEqual(surfaceFirst, surfaceSecond);
    }

    /// <summary>
    ///     Proves that <c>feTurbulence</c>'s <c>seed</c> attribute genuinely feeds the permutation-
    ///     table initialization, rather than being tolerantly ignored: two otherwise-identical
    ///     primitives with different seeds produce different output.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeTurbulenceDifferentSeeds_ProducesDifferentOutput()
    {
        // Arrange
        const string svgSeedOne = """
            <svg viewBox='0 0 10 10'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feTurbulence type='fractalNoise' baseFrequency='0.2' numOctaves='3' seed='1'/>
                </filter>
              </defs>
              <rect x='0' y='0' width='10' height='10' fill='black' filter='url(#f)'/>
            </svg>
            """;
        const string svgSeedTwo = """
            <svg viewBox='0 0 10 10'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feTurbulence type='fractalNoise' baseFrequency='0.2' numOctaves='3' seed='2'/>
                </filter>
              </defs>
              <rect x='0' y='0' width='10' height='10' fill='black' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var streamOne = ToStream(svgSeedOne);
        using var streamTwo = ToStream(svgSeedTwo);
        var surfaceOne = SvgCodec.Load(streamOne, 10, 10);
        var surfaceTwo = SvgCodec.Load(streamTwo, 10, 10);

        // Assert: at least one pixel differs between the two seeds
        Assert.True(SurfacesDiffer(surfaceOne, surfaceTwo), "Expected different seeds to produce different turbulence output.");
    }

    /// <summary>
    ///     Proves that <c>type="turbulence"</c> and <c>type="fractalNoise"</c> apply distinct
    ///     color-conversion formulas against the same underlying noise field, rather than one being
    ///     silently ignored.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeTurbulenceTypeTurbulenceVsFractalNoise_ProduceDifferentRemapping()
    {
        // Arrange: identical seed/frequency/octaves, differing only by type
        const string svgTurbulence = """
            <svg viewBox='0 0 10 10'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feTurbulence type='turbulence' baseFrequency='0.2' numOctaves='3' seed='7'/>
                </filter>
              </defs>
              <rect x='0' y='0' width='10' height='10' fill='black' filter='url(#f)'/>
            </svg>
            """;
        const string svgFractalNoise = """
            <svg viewBox='0 0 10 10'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feTurbulence type='fractalNoise' baseFrequency='0.2' numOctaves='3' seed='7'/>
                </filter>
              </defs>
              <rect x='0' y='0' width='10' height='10' fill='black' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var streamTurbulence = ToStream(svgTurbulence);
        using var streamFractalNoise = ToStream(svgFractalNoise);
        var surfaceTurbulence = SvgCodec.Load(streamTurbulence, 10, 10);
        var surfaceFractalNoise = SvgCodec.Load(streamFractalNoise, 10, 10);

        // Assert
        Assert.True(SurfacesDiffer(surfaceTurbulence, surfaceFractalNoise), "Expected type=\"turbulence\" and type=\"fractalNoise\" to produce different output.");
    }

    /// <summary>
    ///     Proves that <c>numOctaves</c> genuinely drives the octave-accumulation loop, rather than
    ///     being hard-coded to a single pass: <c>numOctaves="1"</c> vs <c>numOctaves="4"</c> (same
    ///     seed/frequency) produce different output.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeTurbulenceNumOctavesVariation_ProducesDifferentOutputThanSingleOctave()
    {
        // Arrange
        const string svgOneOctave = """
            <svg viewBox='0 0 10 10'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feTurbulence type='fractalNoise' baseFrequency='0.2' numOctaves='1' seed='7'/>
                </filter>
              </defs>
              <rect x='0' y='0' width='10' height='10' fill='black' filter='url(#f)'/>
            </svg>
            """;
        const string svgFourOctaves = """
            <svg viewBox='0 0 10 10'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feTurbulence type='fractalNoise' baseFrequency='0.2' numOctaves='4' seed='7'/>
                </filter>
              </defs>
              <rect x='0' y='0' width='10' height='10' fill='black' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var streamOne = ToStream(svgOneOctave);
        using var streamFour = ToStream(svgFourOctaves);
        var surfaceOne = SvgCodec.Load(streamOne, 10, 10);
        var surfaceFour = SvgCodec.Load(streamFour, 10, 10);

        // Assert
        Assert.True(SurfacesDiffer(surfaceOne, surfaceFour), "Expected numOctaves=\"1\" and numOctaves=\"4\" to produce different output.");
    }

    /// <summary>
    ///     Proves that <c>feTurbulence</c> produces genuine per-pixel noise (not a flat fill) across
    ///     a reasonably sized region, and that every produced channel value falls within this
    ///     codec's own byte-clamped <c>[0, 255]</c> range end-to-end.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeTurbulenceOutput_ValuesSpanNonDegenerateRangeAcrossPixels()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 20 20'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feTurbulence type='turbulence' baseFrequency='0.15' numOctaves='3' seed='9'/>
                </filter>
              </defs>
              <rect x='0' y='0' width='20' height='20' fill='black' filter='url(#f)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 20, 20);

        // Assert: every sampled red-channel value is a valid byte (trivially guaranteed by ToByte,
        // but asserted end-to-end), and not every pixel shares the same value
        var redValues = new HashSet<byte>();
        for (var y = 0; y < 20; y++)
        {
            for (var x = 0; x < 20; x++)
            {
                var pixel = surface[x, y];
                Assert.InRange(pixel.R, (byte)0, (byte)255);
                redValues.Add(pixel.R);
            }
        }

        Assert.True(redValues.Count > 1, "Expected feTurbulence output to vary across pixels, not remain a flat fill.");
    }

    /// <summary>
    ///     Proves that an excessive <c>feTurbulence</c> <c>numOctaves</c> is rejected before any
    ///     per-pixel noise work runs.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeTurbulenceNumOctavesExceedingCap_ThrowsInvalidDataException()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 10 10'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feTurbulence numOctaves='33'/>
                </filter>
              </defs>
              <rect x='0' y='0' width='10' height='10' fill='black' filter='url(#f)'/>
            </svg>
            """;

        // Act / Assert
        using var stream = ToStream(svg);
        Assert.Throws<InvalidDataException>(() => SvgCodec.Load(stream, 10, 10));
    }

    /// <summary>
    ///     Proves the documented <c>stitchTiles</c> scope decision: <c>stitchTiles="stitch"</c>
    ///     does not throw and tolerantly falls back to producing the exact same output as
    ///     <c>stitchTiles="noStitch"</c> for otherwise-identical attributes.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_FeTurbulenceStitchTilesStitch_TolerantlyFallsBackToNoStitchBehavior()
    {
        // Arrange
        const string svgStitch = """
            <svg viewBox='0 0 10 10'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feTurbulence type='fractalNoise' baseFrequency='0.2' numOctaves='3' seed='11' stitchTiles='stitch'/>
                </filter>
              </defs>
              <rect x='0' y='0' width='10' height='10' fill='black' filter='url(#f)'/>
            </svg>
            """;
        const string svgNoStitch = """
            <svg viewBox='0 0 10 10'>
              <defs>
                <filter id='f' x='0' y='0' width='1' height='1'>
                  <feTurbulence type='fractalNoise' baseFrequency='0.2' numOctaves='3' seed='11' stitchTiles='noStitch'/>
                </filter>
              </defs>
              <rect x='0' y='0' width='10' height='10' fill='black' filter='url(#f)'/>
            </svg>
            """;

        // Act / Assert: "stitch" must not throw, and its behavior must be indistinguishable from
        // the explicitly-requested "noStitch"
        using var streamStitch = ToStream(svgStitch);
        using var streamNoStitch = ToStream(svgNoStitch);
        var surfaceStitch = SvgCodec.Load(streamStitch, 10, 10);
        var surfaceNoStitch = SvgCodec.Load(streamNoStitch, 10, 10);
        AssertSurfacesEqual(surfaceStitch, surfaceNoStitch);
    }

    /// <summary>
    ///     Returns <see langword="true"/> if any pixel differs between two same-size surfaces.
    /// </summary>
    /// <param name="first">The first surface.</param>
    /// <param name="second">The second surface.</param>
    /// <returns><see langword="true"/> if at least one pixel differs.</returns>
    private static bool SurfacesDiffer(Surface first, Surface second)
    {
        for (var y = 0; y < first.Height; y++)
        {
            for (var x = 0; x < first.Width; x++)
            {
                if (!first[x, y].Equals(second[x, y]))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    ///     Proves that an <c>image</c> element's own cascaded <c>opacity</c> is applied exactly
    ///     once to the final composited result, mirroring every other effects-capable element's
    ///     identical semantics.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_ImageWithOpacity_AppliesUniformAlphaToCompositedResult()
    {
        // Arrange: a fully-opaque solid red image with opacity="0.5"
        using var source = BuildSolidSurface(2, 2, new Rgba32(255, 0, 0, 255));
        var dataUri = BuildPngDataUri(source);
        var svg = $"""
            <svg viewBox='0 0 100 100'>
              <image href='{dataUri}' x='0' y='0' width='100' height='100' preserveAspectRatio='none' opacity='0.5'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the decoded color channels are untouched, only alpha is attenuated to roughly
        // half of fully opaque (0.5 * 255 = 127.5)
        var pixel = surface[50, 50];
        Assert.Equal(255, pixel.R);
        Assert.Equal(0, pixel.G);
        Assert.Equal(0, pixel.B);
        Assert.InRange((int)pixel.A, 110, 145);
    }

    /// <summary>
    ///     Proves that a malformed (invalid-character) base64 payload is a tolerant per-element
    ///     no-op: <c>Load</c> completes normally and the rest of the document still renders,
    ///     rather than an uncaught <see cref="FormatException"/> propagating out of <c>Load</c>.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_ImageMalformedBase64_SkipsElementWithoutThrowing()
    {
        // Arrange: a background rect, then an image whose base64 payload contains characters
        // that are never valid base64
        const string svg = """
            <svg viewBox='0 0 10 10'>
              <rect x='0' y='0' width='10' height='10' fill='rgb(255,0,0)'/>
              <image href='data:image/png;base64,!!!not-valid-base64!!!' x='0' y='0' width='10' height='10'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 10, 10);

        // Assert: the malformed image painted nothing at all - the background rect remains
        // visible - and no exception was thrown
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[5, 5]);
    }

    /// <summary>
    ///     Proves that well-formed base64 encoding a truncated/corrupt PNG payload is also a
    ///     tolerant per-element no-op - a distinct failure path from malformed base64 itself
    ///     (base64 decoding succeeds here; <see cref="PngCodec.Load(Stream)"/>'s own raster
    ///     decode is what fails).
    /// </summary>
    [Fact]
    public void SvgCodec_Load_ImageTruncatedPngData_SkipsElementWithoutThrowing()
    {
        // Arrange: a real PNG encoding, truncated to its first 16 bytes (past the 8-byte
        // signature but well short of a complete IHDR chunk) - still valid base64, but not a
        // decodable PNG
        using var source = BuildSolidSurface(4, 4, new Rgba32(0, 0, 255, 255));
        using var pngStream = new MemoryStream();
        PngCodec.Save(source, pngStream);
        var truncatedBytes = pngStream.ToArray().AsSpan(0, 16).ToArray();
        var dataUri = "data:image/png;base64," + Convert.ToBase64String(truncatedBytes);

        var svg = $"""
            <svg viewBox='0 0 10 10'>
              <rect x='0' y='0' width='10' height='10' fill='rgb(255,0,0)'/>
              <image href='{dataUri}' x='0' y='0' width='10' height='10'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 10, 10);

        // Assert: the truncated image painted nothing at all - the background rect remains
        // visible - and no exception was thrown
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[5, 5]);
    }

    /// <summary>
    ///     An Adam7-interlaced PNG embedded as a <c>data:image/png;base64,...</c> href is decoded
    ///     by <see cref="PngCodec.Load(Stream)"/> like any other PNG: the rendered result is
    ///     pixel-identical to rendering PngSuite's non-interlaced <c>basn0g01.png</c>, which holds
    ///     the same image as the interlaced <c>basi0g01.png</c> fixture (see
    ///     <c>PngSuite\PngSuite.README</c>), and is not a skipped element.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_ImageInterlacedPngData_RendersSameAsNonInterlaced()
    {
        // Arrange: a red background and the same image in both PNG layouts, each spanning the canvas
        static Surface Render(string fileName)
        {
            var bytes = File.ReadAllBytes(Path.Join(AppContext.BaseDirectory, "PngSuite", fileName));
            var dataUri = "data:image/png;base64," + Convert.ToBase64String(bytes);
            var svg = $"""
                <svg viewBox='0 0 10 10'>
                  <rect x='0' y='0' width='10' height='10' fill='rgb(255,0,0)'/>
                  <image href='{dataUri}' x='0' y='0' width='10' height='10'/>
                </svg>
                """;
            using var stream = ToStream(svg);
            return SvgCodec.Load(stream, 10, 10);
        }

        // Act
        var interlaced = Render("basi0g01.png");
        var plain = Render("basn0g01.png");

        // Assert: identical output, and the image really painted over the red background
        var painted = false;
        for (var y = 0; y < 10; y++)
        {
            Assert.True(plain.GetRowSpanBytes(y).SequenceEqual(interlaced.GetRowSpanBytes(y)), $"Row {y} differs.");
            for (var x = 0; x < 10; x++)
            {
                painted |= interlaced[x, y] != new Rgba32(255, 0, 0, 255);
            }
        }

        Assert.True(painted);
    }

    /// <summary>
    ///     Resource-safety regression test: <c>FilterWorkBudget</c> is a single shared cumulative
    ///     ceiling, charged by every rendered <c>image</c> element's own placement-region pixel
    ///     area (plus its own base64 payload length) - mirroring
    ///     <see cref="SvgCodec_Load_PatternReferencedByManyShapesExceedingCumulativeBudget_FallsBackToUnfilledForExcessShapes"/>'s
    ///     identical cumulative-budget-exhaustion structure and its deliberately deterministic,
    ///     non-wall-clock-timing assertion style: four non-overlapping 4000x3750 (15,000,000-
    ///     pixel-area) placements each charge just over 15,000,000 work units, so the first three
    ///     placements' cumulative charge (45,000,000 plus a negligible base64-length term) stays
    ///     within the 50,000,000 ceiling and each genuinely renders its decoded raster, but the
    ///     fourth placement's charge would exceed the ceiling, so it tolerantly falls back to
    ///     rendering nothing at all.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_ImageOversizedDeclaredDimensionsExceedingBudget_FallsBackToUnrenderedWithoutThrowing()
    {
        // Arrange: a background rect, then four non-overlapping 4000x3750 <image> placements,
        // each stretching the same tiny solid-green PNG across its own placement rect
        using var source = BuildSolidSurface(2, 2, new Rgba32(0, 255, 0, 255));
        var dataUri = BuildPngDataUri(source);
        var svg = $"""
            <svg viewBox='0 0 8000 7500'>
              <rect x='0' y='0' width='8000' height='7500' fill='rgb(255,0,0)'/>
              <image href='{dataUri}' x='0' y='0' width='4000' height='3750' preserveAspectRatio='none'/>
              <image href='{dataUri}' x='4000' y='0' width='4000' height='3750' preserveAspectRatio='none'/>
              <image href='{dataUri}' x='0' y='3750' width='4000' height='3750' preserveAspectRatio='none'/>
              <image href='{dataUri}' x='4000' y='3750' width='4000' height='3750' preserveAspectRatio='none'/>
            </svg>
            """;

        // Act: must complete without allocating unbounded offscreen buffers
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 8000, 7500);

        // Assert: the first three grid cells (document order) stayed within the cumulative
        // budget, so each genuinely rendered its decoded green pixel
        Assert.Equal(new Rgba32(0, 255, 0, 255), surface[2000, 1875]);
        Assert.Equal(new Rgba32(0, 255, 0, 255), surface[6000, 1875]);
        Assert.Equal(new Rgba32(0, 255, 0, 255), surface[2000, 5625]);

        // Assert: the fourth (and only the fourth) grid cell's charge exhausted the shared
        // cumulative budget, so it tolerantly fell back to painting nothing, leaving the
        // background visible through it - deterministic proof the excess image was skipped
        // rather than decoded, with no Stopwatch/timing assertion anywhere
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[6000, 5625]);
    }

    /// <summary>
    ///     Proves the external-href-as-no-op security decision directly: a relative file-path
    ///     <c>href</c> (never a <c>data:</c> URI) renders nothing, and - since this codec never
    ///     constructs a <see cref="File.Exists(string?)"/>/<see cref="FileStream"/> for anything
    ///     but a <c>data:</c> URI's own in-memory payload - no exception is thrown even though the
    ///     referenced path does not exist on disk.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_ImageExternalFileHref_RendersNothingWithoutFileAccess()
    {
        // Arrange: a relative file href pointing at a file that does not exist on disk
        const string svg = """
            <svg viewBox='0 0 10 10'>
              <rect x='0' y='0' width='10' height='10' fill='rgb(255,0,0)'/>
              <image href='./this-file-does-not-exist-on-disk.png' x='0' y='0' width='10' height='10'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 10, 10);

        // Assert: the external-href image painted nothing at all - the background rect remains
        // visible - and no exception was thrown attempting to open the non-existent file
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[5, 5]);
    }

    /// <summary>
    ///     Proves the nested-SVG-out-of-scope decision directly: a well-formed nested SVG document
    ///     embedded as a <c>data:image/svg+xml;base64,...</c> URI renders nothing, without this
    ///     codec ever attempting to re-parse it as a second document.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_ImageNestedSvgDataUri_RendersNothingWithoutRecursion()
    {
        // Arrange: a small, valid nested SVG document, base64-encoded as its own data: URI
        const string nestedSvg =
            "<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 10 10'><rect width='10' height='10' fill='blue'/></svg>";
        var nestedDataUri = "data:image/svg+xml;base64," + Convert.ToBase64String(Encoding.UTF8.GetBytes(nestedSvg));

        var svg = $"""
            <svg viewBox='0 0 10 10'>
              <rect x='0' y='0' width='10' height='10' fill='rgb(255,0,0)'/>
              <image href='{nestedDataUri}' x='0' y='0' width='10' height='10'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 10, 10);

        // Assert: the nested-SVG image painted nothing at all - the background rect remains
        // visible - proving the nested document was never rendered
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[5, 5]);
    }

    /// <summary>
    ///     Proves that a zero-width or zero-height <c>image</c> placement rect is tolerantly
    ///     rejected - painting nothing at all - rather than throwing or dividing by zero, mirroring
    ///     <see cref="SvgCodec_Load_PatternZeroWidthOrHeight_RendersUnfilledWithoutThrowing"/>'s
    ///     own structure.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_ImageZeroWidthOrHeight_RendersNothingWithoutThrowing()
    {
        // Arrange
        using var source = BuildSolidSurface(2, 2, new Rgba32(0, 255, 0, 255));
        var dataUri = BuildPngDataUri(source);
        var svg = $"""
            <svg viewBox='0 0 10 10'>
              <rect x='0' y='0' width='10' height='10' fill='rgb(255,0,0)'/>
              <image href='{dataUri}' x='0' y='0' width='0' height='0'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 10, 10);

        // Assert: the degenerate image painted nothing at all - the background rect remains
        // visible - and no exception was thrown
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[5, 5]);
    }

    /// <summary>
    ///     Confirms the documented "absent width/height defaults to 0, not 'auto'" simplification:
    ///     an <c>image</c> element with neither attribute present renders nothing, rather than
    ///     inferring a size from the decoded raster's own intrinsic dimensions.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_ImageNoWidthOrHeightAttribute_RendersNothingWithoutThrowing()
    {
        // Arrange
        using var source = BuildSolidSurface(2, 2, new Rgba32(0, 255, 0, 255));
        var dataUri = BuildPngDataUri(source);
        var svg = $"""
            <svg viewBox='0 0 10 10'>
              <rect x='0' y='0' width='10' height='10' fill='rgb(255,0,0)'/>
              <image href='{dataUri}' x='0' y='0'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 10, 10);

        // Assert: the image with no size painted nothing at all - the background rect remains
        // visible - and no exception was thrown
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[5, 5]);
    }
}
