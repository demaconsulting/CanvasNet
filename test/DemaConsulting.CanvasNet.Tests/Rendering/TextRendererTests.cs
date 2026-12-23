using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Drawing;
using DemaConsulting.CanvasNet.Fonts;
using DemaConsulting.CanvasNet.Geometry;
using DemaConsulting.CanvasNet.Rendering;
using DemaConsulting.CanvasNet.Tests.TestSupport;
using DemaConsulting.Fonts.NotoMath;
using GeoPath = DemaConsulting.CanvasNet.Geometry.Path;

namespace DemaConsulting.CanvasNet.Tests.Rendering;

/// <summary>Unit tests for <see cref="TextRenderer"/>.</summary>
public class TextRendererTests
{
    // Synthetic font: two glyphs.
    //   .notdef (index 0) with advance 0
    //   'A' (codepoint 65, index 1) with advance 500 units, outline is a triangle.
    // Ascender 800, descender -200. UnitsPerEm 1000.
    // Kerning pair (1, 1): -50.
    private static TrueTypeFont NewFont()
    {
        var notdef = SyntheticFontBuilder.SimpleGlyph(); // zero contours
        var glyphA = SyntheticFontBuilder.SimpleGlyph(
            [(0, 0, true), (500, 0, true), (250, 800, true)]);

        var kern = SyntheticFontBuilder.KernFormat0([(1, 1, -50)]);
        var cmap = SyntheticFontBuilder.CmapFormat4(3, 1, [(65, 1)]);

        var data = new SyntheticFontBuilder()
            .AddTable("head", SyntheticFontBuilder.Head(1000, 0))
            .AddTable("maxp", SyntheticFontBuilder.Maxp(2))
            .AddTable("hhea", SyntheticFontBuilder.Hhea(800, -200, 50, 2))
            .AddTable("hmtx", SyntheticFontBuilder.Hmtx([0, 500]))
            .AddTable("loca", SyntheticFontBuilder.Loca([notdef.Length, glyphA.Length], longFormat: false))
            .AddTable("glyf", [.. notdef, .. glyphA])
            .AddTable("cmap", cmap)
            .AddTable("kern", kern)
            .Build();

        using var stream = new MemoryStream(data);
        return TrueTypeFont.Load(stream);
    }

    /// <summary>TextRenderer_MeasureText_EmptyString_ReturnsZeroWidth.</summary>
    [Fact]
    public void TextRenderer_MeasureText_EmptyString_ReturnsZeroWidth()
    {
        var font = NewFont();
        Assert.Equal(0f, TextRenderer.MeasureText("", font, 16f).Width);
    }

    /// <summary>TextRenderer_MeasureText_SingleGlyph_ReturnsAdvanceWidthScaledBySize.</summary>
    [Fact]
    public void TextRenderer_MeasureText_SingleGlyph_ReturnsAdvanceWidthScaledBySize()
    {
        var font = NewFont();
        var metrics = TextRenderer.MeasureText("A", font, 20f);
        // Advance 500 units * (20 / 1000) = 10.
        Assert.Equal(10f, metrics.Width, 4);
    }

    /// <summary>TextRenderer_MeasureText_MultipleGlyphs_SumsAdvancesAndAppliesKerning.</summary>
    [Fact]
    public void TextRenderer_MeasureText_MultipleGlyphs_SumsAdvancesAndAppliesKerning()
    {
        var font = NewFont();
        var metrics = TextRenderer.MeasureText("AA", font, 100f);
        // Two glyphs: 500 + kern(1,1) = -50 + 500 = 950 units * (100/1000) = 95.
        Assert.Equal(95f, metrics.Width, 3);
    }

    /// <summary>TextRenderer_MeasureText_ReturnsAscentAndDescentFromFontMetrics.</summary>
    [Fact]
    public void TextRenderer_MeasureText_ReturnsAscentAndDescentFromFontMetrics()
    {
        var font = NewFont();
        var metrics = TextRenderer.MeasureText("A", font, 100f);
        Assert.Equal(80f, metrics.Ascent, 3);
        Assert.Equal(20f, metrics.Descent, 3);
    }

    /// <summary>
    ///     A synthetic font whose <c>hhea.descender</c> is stored as a POSITIVE value, unlike
    ///     the normal (and every other test's) negative-descender convention. The font loader
    ///     preserves whatever sign the font file happens to use, without enforcing negativity, so
    ///     this exercises the documented "Descent is the absolute value of the descender"
    ///     contract against a font that violates the usual sign convention.
    /// </summary>
    private static TrueTypeFont NewFontWithPositiveDescender()
    {
        var notdef = SyntheticFontBuilder.SimpleGlyph();
        var glyphA = SyntheticFontBuilder.SimpleGlyph(
            [(0, 0, true), (500, 0, true), (250, 800, true)]);

        var cmap = SyntheticFontBuilder.CmapFormat4(3, 1, [(65, 1)]);

        var data = new SyntheticFontBuilder()
            .AddTable("head", SyntheticFontBuilder.Head(1000, 0))
            .AddTable("maxp", SyntheticFontBuilder.Maxp(2))
            .AddTable("hhea", SyntheticFontBuilder.Hhea(800, 200, 0, 2)) // descender is POSITIVE 200
            .AddTable("hmtx", SyntheticFontBuilder.Hmtx([0, 500]))
            .AddTable("loca", SyntheticFontBuilder.Loca([notdef.Length, glyphA.Length], longFormat: false))
            .AddTable("glyf", [.. notdef, .. glyphA])
            .AddTable("cmap", cmap)
            .Build();

        using var stream = new MemoryStream(data);
        return TrueTypeFont.Load(stream);
    }

    /// <summary>
    ///     TextRenderer_MeasureText_PositiveRawDescender_ReturnsPositiveAbsoluteDescent.
    /// </summary>
    /// <remarks>
    ///     Regression test: <see cref="TextMetrics.Descent"/> is documented as the absolute value
    ///     of the font descender. A bare negation of a POSITIVE raw <c>hhea.descender</c> (as
    ///     produced by a font that doesn't follow the usual negative-descender convention) would
    ///     incorrectly yield a negative Descent; taking the absolute value keeps it positive
    ///     regardless of the font's sign convention. Distinct from
    ///     <see cref="TextRenderer_MeasureText_ReturnsAscentAndDescentFromFontMetrics"/>, which
    ///     covers the normal negative-descender case.
    /// </remarks>
    [Fact]
    public void TextRenderer_MeasureText_PositiveRawDescender_ReturnsPositiveAbsoluteDescent()
    {
        var font = NewFontWithPositiveDescender();
        var metrics = TextRenderer.MeasureText("A", font, 100f);

        // Raw descender is +200 units * (100/1000) = 20; the absolute value is still +20, not
        // -20 (which a bare `-font.Descender * scale` negation would have produced).
        Assert.Equal(20f, metrics.Descent, 3);
        Assert.True(metrics.Descent >= 0f, "Descent must be non-negative regardless of the font's descender sign convention.");
    }

    /// <summary>TextRenderer_MeasureText_NonFiniteSize_ThrowsArgumentOutOfRangeException.</summary>
    [Fact]
    public void TextRenderer_MeasureText_NonFiniteSize_ThrowsArgumentOutOfRangeException()
    {
        var font = NewFont();
        Assert.Throws<ArgumentOutOfRangeException>(() => TextRenderer.MeasureText("A", font, float.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => TextRenderer.MeasureText("A", font, 0f));
        Assert.Throws<ArgumentOutOfRangeException>(() => TextRenderer.MeasureText("A", font, -1f));
    }

    /// <summary>TextRenderer_MeasureText_NullText_ThrowsArgumentNullException.</summary>
    [Fact]
    public void TextRenderer_MeasureText_NullText_ThrowsArgumentNullException()
    {
        var font = NewFont();
        Assert.Throws<ArgumentNullException>(() => TextRenderer.MeasureText(null!, font, 16f));
    }

    /// <summary>TextRenderer_MeasureText_NullFont_ThrowsArgumentNullException.</summary>
    [Fact]
    public void TextRenderer_MeasureText_NullFont_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => TextRenderer.MeasureText("A", null!, 16f));
    }

    /// <summary>TextRenderer_DrawText_NullText_ThrowsArgumentNullException.</summary>
    [Fact]
    public void TextRenderer_DrawText_NullText_ThrowsArgumentNullException()
    {
        var context = new DrawingContext(new Surface(64, 64));
        Assert.Throws<ArgumentNullException>(() => context.DrawText(null!, 0, 0, TextAlign.Left, NewFont(), 16f, new Rgba32(0, 0, 0, 255)));
    }

    /// <summary>TextRenderer_DrawText_NullFont_ThrowsArgumentNullException.</summary>
    [Fact]
    public void TextRenderer_DrawText_NullFont_ThrowsArgumentNullException()
    {
        var context = new DrawingContext(new Surface(64, 64));
        Assert.Throws<ArgumentNullException>(() => context.DrawText("A", 0, 0, TextAlign.Left, null!, 16f, new Rgba32(0, 0, 0, 255)));
    }

    /// <summary>TextRenderer_DrawText_InvalidAlign_ThrowsArgumentOutOfRangeException.</summary>
    [Fact]
    public void TextRenderer_DrawText_InvalidAlign_ThrowsArgumentOutOfRangeException()
    {
        var context = new DrawingContext(new Surface(64, 64));
        Assert.Throws<ArgumentOutOfRangeException>(() => context.DrawText("A", 0, 0, (TextAlign)99, NewFont(), 16f, new Rgba32(0, 0, 0, 255)));
    }

    /// <summary>TextRenderer_DrawText_LeftAlign_RendersGlyphsWithoutThrowing.</summary>
    [Fact]
    public void TextRenderer_DrawText_LeftAlign_RendersGlyphsWithoutThrowing()
    {
        var context = new DrawingContext(new Surface(128, 64));
        context.DrawText("A", 10, 40, TextAlign.Left, NewFont(), 24f, new Rgba32(255, 0, 0, 255));

        // Verify some pixels were painted.
        var count = 0;
        for (var y = 0; y < context.Surface.Height; y++)
        {
            foreach (var px in context.Surface.GetRowSpan(y))
            {
                if (px.A > 0)
                {
                    count++;
                }
            }
        }

        Assert.True(count > 0, "DrawText produced no pixels");
    }

    /// <summary>TextRenderer_DrawText_CenterAlign_CentersRunAroundGivenX.</summary>
    [Fact]
    public void TextRenderer_DrawText_CenterAlign_CentersRunAroundGivenX()
    {
        // With Center alignment and text width W, the run left edge lands at x - W/2. Rendering
        // then produces pixels centered around x. We assert consistency by comparing to Left
        // alignment at x - W/2.
        var font = NewFont();
        var metrics = TextRenderer.MeasureText("A", font, 24f);
        var color = new Rgba32(0, 128, 0, 255);

        var s1 = new Surface(128, 64);
        new DrawingContext(s1).DrawText("A", 64, 40, TextAlign.Center, font, 24f, color);

        var s2 = new Surface(128, 64);
        new DrawingContext(s2).DrawText("A", 64 - metrics.Width / 2f, 40, TextAlign.Left, font, 24f, color);

        // Byte-identical.
        for (var y = 0; y < s1.Height; y++)
        {
            var r1 = s1.GetRowSpanBytes(y);
            var r2 = s2.GetRowSpanBytes(y);
            Assert.True(r1.SequenceEqual(r2), $"Row {y} mismatch");
        }
    }

    /// <summary>TextRenderer_DrawText_RightAlign_PlacesLastGlyphEndAtGivenX.</summary>
    [Fact]
    public void TextRenderer_DrawText_RightAlign_PlacesLastGlyphEndAtGivenX()
    {
        var font = NewFont();
        var metrics = TextRenderer.MeasureText("A", font, 24f);
        var color = new Rgba32(0, 128, 0, 255);

        var s1 = new Surface(128, 64);
        new DrawingContext(s1).DrawText("A", 100, 40, TextAlign.Right, font, 24f, color);

        var s2 = new Surface(128, 64);
        new DrawingContext(s2).DrawText("A", 100 - metrics.Width, 40, TextAlign.Left, font, 24f, color);

        for (var y = 0; y < s1.Height; y++)
        {
            Assert.True(s1.GetRowSpanBytes(y).SequenceEqual(s2.GetRowSpanBytes(y)));
        }
    }

    /// <summary>TextRenderer_DrawText_UnderTranslatedDrawingContext_ShiftsGlyphsByTranslation.</summary>
    [Fact]
    public void TextRenderer_DrawText_UnderTranslatedDrawingContext_ShiftsGlyphsByTranslation()
    {
        var font = NewFont();
        var color = new Rgba32(0, 0, 0, 255);

        var s1 = new Surface(128, 64);
        var c1 = new DrawingContext(s1);
        c1.Translate(10, 0);
        c1.DrawText("A", 5, 40, TextAlign.Left, font, 24f, color);

        var s2 = new Surface(128, 64);
        new DrawingContext(s2).DrawText("A", 15, 40, TextAlign.Left, font, 24f, color);

        for (var y = 0; y < s1.Height; y++)
        {
            Assert.True(s1.GetRowSpanBytes(y).SequenceEqual(s2.GetRowSpanBytes(y)));
        }
    }

    /// <summary>TextRenderer_DrawText_UnderRotatedDrawingContext_MatchesManuallyPreTransformedGlyphFill.</summary>
    /// <remarks>
    ///     Regression test: translation alone cannot catch an incorrect transform-composition
    ///     order or a sign error in the glyph's y-flip-vs-rotation interaction, since rotation and
    ///     y-flip don't commute. Draws text via <see cref="DrawingContext"/> + <see cref="TextRenderer.DrawText"/>
    ///     inside a Save/Translate/RotateDegrees/Restore block for a 90-degree rotation (re-centered
    ///     onto the surface, since rotating strictly about the origin would carry the glyph
    ///     off-canvas), then independently re-derives the same glyph-space transform (scale +
    ///     y-flip + baseline translation, composed with the same rotation-then-recenter current
    ///     transform) and fills the raw glyph outline directly through the static
    ///     <see cref="PathFiller"/> - matching the "compare against manual pre-transform"
    ///     technique used for the gradient-transform fix elsewhere in this PR cycle. The two
    ///     surfaces must be byte-identical.
    /// </remarks>
    [Fact]
    public void TextRenderer_DrawText_UnderRotatedDrawingContext_MatchesManuallyPreTransformedGlyphFill()
    {
        var font = NewFont();
        var color = new Rgba32(0, 200, 100, 255);
        const float x = 0f;
        const float y = 0f;
        const float size = 24f;
        const float angleDegrees = 90f;
        const float centerX = 48f;
        const float centerY = 48f;

        // Act: render "A" via the public DrawingContext + TextRenderer API inside a rotated Save/Restore
        // block. Rotating strictly around the origin would carry the glyph off-canvas (its
        // baseline anchor sits at positive x/y), so a translate-to-center is composed after the
        // rotation: per DrawingContext's documented row-vector prepend order, calling Translate then
        // RotateDegrees means "rotate first (around the origin), then translate" - i.e. the
        // rotated glyph is re-centered onto the surface.
        var rotatedSurface = new Surface(96, 96);
        var rotatedContext = new DrawingContext(rotatedSurface);
        rotatedContext.Save();
        rotatedContext.Translate(centerX, centerY);
        rotatedContext.RotateDegrees(angleDegrees);
        rotatedContext.DrawText("A", x, y, TextAlign.Left, font, size, color);
        rotatedContext.Restore();

        // Assert (manual re-derivation): independently reconstruct the same glyph-space
        // transform TextRenderer.DrawText bakes internally (scale + y-flip, baseline
        // translation, then the context's current transform composed on the outside) and fill the
        // raw glyph outline directly via the static PathFiller, entirely independently of
        // TextRenderer's own implementation.
        var glyphIndex = font.GetGlyphIndex('A');
        var outline = font.GetGlyphOutline(glyphIndex);
        var scale = size / font.UnitsPerEm;
        var rotation = Matrix3x2.CreateRotation(angleDegrees * (MathF.PI / 180f));
        var recenter = Matrix3x2.CreateTranslation(centerX, centerY);
        var currentTransform = rotation * recenter; // matches DrawingContext's Translate-then-RotateDegrees prepend order
        var glyphMatrix = Matrix3x2.CreateScale(scale, -scale) * Matrix3x2.CreateTranslation(x, y) * currentTransform;
        var manualSurface = new Surface(96, 96);
        PathFiller.Fill(manualSurface, outline.Transform(glyphMatrix), color);

        // Assert: both surfaces are painted identically, pixel for pixel, and the render actually
        // produced some non-trivial coverage (guards against a degenerate transform collapsing
        // the glyph to nothing).
        var paintedPixelCount = 0;
        for (var py = 0; py < rotatedSurface.Height; py++)
        {
            var rotatedRow = rotatedSurface.GetRowSpanBytes(py);
            var manualRow = manualSurface.GetRowSpanBytes(py);
            Assert.True(rotatedRow.SequenceEqual(manualRow), $"Row {py} mismatch");

            foreach (var px in rotatedSurface.GetRowSpan(py))
            {
                if (px.A > 0)
                {
                    paintedPixelCount++;
                }
            }
        }

        Assert.True(paintedPixelCount > 0, "DrawText under a rotated drawing context produced no pixels");
    }

    /// <summary>
    ///     Describes a path as one token per start point and per command, in the round-trip text
    ///     format, so two paths can be compared bit for bit.
    /// </summary>
    /// <param name="path">The path to describe.</param>
    /// <returns>The tokens in order, with <c>!closed</c> on a closed subpath's start token.</returns>
    private static List<string> Describe(GeoPath path)
    {
        static string P(Vector2 v) => $"{v.X:R},{v.Y:R}";

        var tokens = new List<string>();
        foreach (var subpath in path.Subpaths)
        {
            tokens.Add($"M{P(subpath.Start)}{(subpath.IsClosed ? "!closed" : string.Empty)}");
            foreach (var c in subpath.Commands)
            {
                tokens.Add(c.Type switch
                {
                    PathCommandType.LineTo => $"L{P(c.EndPoint)}",
                    PathCommandType.QuadraticBezierTo => $"Q{P(c.Control1)} {P(c.EndPoint)}",
                    PathCommandType.CubicBezierTo => $"C{P(c.Control1)} {P(c.Control2)} {P(c.EndPoint)}",
                    _ => "Z",
                });
            }
        }

        return tokens;
    }

    /// <summary>
    ///     Test-local copy of the glyph-run algorithm the SVG codec used before
    ///     <see cref="TextRenderer.CreateTextPath"/> existed (its own measurement pass, anchor offset,
    ///     and per-point re-issue of each glyph outline); the independent oracle for the equivalence test.
    /// </summary>
    /// <param name="text">The text to lay out.</param>
    /// <param name="font">The font.</param>
    /// <param name="fontSize">The font size.</param>
    /// <param name="origin">The anchor position.</param>
    /// <param name="anchor">0 = start, 1 = middle, 2 = end.</param>
    /// <returns>The combined path.</returns>
    private static GeoPath LegacyGlyphRun(string text, TrueTypeFont font, float fontSize, Vector2 origin, int anchor)
    {
        var scale = fontSize / font.UnitsPerEm;

        // Measurement pass: total advance including kerning
        var total = 0f;
        int? previous = null;
        foreach (var rune in text.EnumerateRunes())
        {
            var glyph = font.GetGlyphIndex(rune.Value);
            if (previous.HasValue)
            {
                total += font.GetKerning(previous.Value, glyph) * scale;
            }

            total += font.GetAdvanceWidth(glyph) * scale;
            previous = glyph;
        }

        var offset = anchor switch { 1 => total / 2f, 2 => total, _ => 0f };
        var builder = new PathBuilder();
        var pen = origin.X - offset;
        previous = null;
        foreach (var rune in text.EnumerateRunes())
        {
            var glyph = font.GetGlyphIndex(rune.Value);
            if (previous.HasValue)
            {
                pen += font.GetKerning(previous.Value, glyph) * scale;
            }

            var outline = font.GetGlyphOutline(glyph);
            if (outline.Subpaths.Count > 0)
            {
                var m = Matrix3x2.CreateScale(scale, -scale) * Matrix3x2.CreateTranslation(pen, origin.Y);
                foreach (var subpath in outline.Subpaths)
                {
                    builder.MoveTo(Vector2.Transform(subpath.Start, m));
                    foreach (var c in subpath.Commands)
                    {
                        switch (c.Type)
                        {
                            case PathCommandType.LineTo:
                                builder.LineTo(Vector2.Transform(c.EndPoint, m));
                                break;
                            case PathCommandType.QuadraticBezierTo:
                                builder.QuadraticBezierTo(Vector2.Transform(c.Control1, m), Vector2.Transform(c.EndPoint, m));
                                break;
                            case PathCommandType.CubicBezierTo:
                                builder.CubicBezierTo(Vector2.Transform(c.Control1, m), Vector2.Transform(c.Control2, m), Vector2.Transform(c.EndPoint, m));
                                break;
                            case PathCommandType.Close:
                                builder.Close();
                                break;
                        }
                    }
                }
            }

            pen += font.GetAdvanceWidth(glyph) * scale;
            previous = glyph;
        }

        return builder.Build();
    }

    /// <summary>
    ///     Proves that a left-aligned run places each glyph outline at the pen position (previous advance plus
    ///     kerning), y-flipped about the baseline and scaled to the requested size.
    /// </summary>
    [Fact]
    public void TextRenderer_CreateTextPath_LeftAlign_MatchesGlyphOutlinesPlacedAtPenWithKerning()
    {
        // Arrange: "AA" at size 100 (scale 0.1): the glyph is a triangle (0,0) (500,0) (250,800); the second
        // glyph's pen is 10 + 50 (advance) - 5 (kern -50 units) = 55
        var font = NewFont();

        // Act
        var path = TextRenderer.CreateTextPath("AA", font, 100f, 10f, 200f);

        // Assert: two triangles with baseline y = 200 and apex 80 units above it
        Assert.Equal(2, path.Subpaths.Count);
        var expectedPens = new[] { 10f, 55f };
        for (var i = 0; i < 2; i++)
        {
            var subpath = path.Subpaths[i];
            Assert.Equal(expectedPens[i], subpath.Start.X, 3);
            Assert.Equal(200f, subpath.Start.Y, 3);
            Assert.Equal(expectedPens[i] + 50f, subpath.Commands[0].EndPoint.X, 3);
            Assert.Equal(200f, subpath.Commands[0].EndPoint.Y, 3);
            Assert.Equal(expectedPens[i] + 25f, subpath.Commands[1].EndPoint.X, 3);
            Assert.Equal(120f, subpath.Commands[1].EndPoint.Y, 3);
        }
    }

    /// <summary>
    ///     Proves that center alignment shifts the run left by half of its measured width.
    /// </summary>
    [Fact]
    public void TextRenderer_CreateTextPath_CenterAlign_ShiftsRunByHalfMeasuredWidth()
    {
        // Arrange: "AA" measures 95 at size 100
        var font = NewFont();

        // Act
        var path = TextRenderer.CreateTextPath("AA", font, 100f, 100f, 0f, TextAlign.Center);

        // Assert: the first glyph starts at 100 - 47.5
        Assert.Equal(52.5f, path.Subpaths[0].Start.X, 3);
    }

    /// <summary>
    ///     Proves that right alignment shifts the run left by its full measured width.
    /// </summary>
    [Fact]
    public void TextRenderer_CreateTextPath_RightAlign_ShiftsRunByFullMeasuredWidth()
    {
        // Arrange: "AA" measures 95 at size 100
        var font = NewFont();

        // Act
        var path = TextRenderer.CreateTextPath("AA", font, 100f, 100f, 0f, TextAlign.Right);

        // Assert: the first glyph starts at 100 - 95
        Assert.Equal(5f, path.Subpaths[0].Start.X, 3);
    }

    /// <summary>
    ///     Proves that a run of glyphs without contours (spaces) yields the empty path.
    /// </summary>
    [Fact]
    public void TextRenderer_CreateTextPath_WhitespaceOnlyText_ReturnsEmptyPath()
    {
        // Arrange: a real font whose space glyph has an advance but no contours
        var font = FontChain.LoadDefault(serif: false, fixedPitch: false, bold: false, italic: false);

        // Act
        var path = TextRenderer.CreateTextPath("   ", font, 16f, 5f, 20f);

        // Assert
        Assert.Empty(path.Subpaths);
    }

    /// <summary>
    ///     Proves that empty text yields the empty path.
    /// </summary>
    [Fact]
    public void TextRenderer_CreateTextPath_EmptyText_ReturnsEmptyPath()
    {
        // Arrange
        var font = NewFont();

        // Act
        var path = TextRenderer.CreateTextPath(string.Empty, font, 16f, 5f, 20f);

        // Assert
        Assert.Same(GeoPath.Empty, path);
    }

    /// <summary>
    ///     Proves that the result is bit-identical to the glyph-run algorithm the SVG codec used before the
    ///     method existed, across texts (kerning pairs, a surrogate pair, a missing glyph), sizes, anchors and
    ///     positions. The legacy algorithm has no fallback, so the texts are ones that either the font covers
    ///     or no font of the standard chain covers (private-use characters).
    /// </summary>
    [Fact]
    public void TextRenderer_CreateTextPath_MatchesLegacyGlyphRunOracle()
    {
        // Arrange: a real font with kerning, and the synthetic font that maps only 'A' (so the texts
        // that are not made of 'A', spaces and private-use characters would be given fallback glyphs)
        var real = FontChain.LoadDefault(serif: false, fixedPitch: false, bold: false, italic: false);
        var fonts = new[] { real, NewFont() };
        var realOnly = new[] { "Hello, World!", "AVATAR To Wa fi" };
        var texts = new[] { "A\U000F0000 AA \uE000", "AAAA", " " };
        var aligns = new[] { TextAlign.Left, TextAlign.Center, TextAlign.Right };

        foreach (var font in fonts)
        {
            foreach (var text in ReferenceEquals(font, real) ? realOnly.Concat(texts) : texts)
            {
                foreach (var size in new[] { 7.5f, 16f, 33.3f })
                {
                    for (var a = 0; a < aligns.Length; a++)
                    {
                        // Act
                        var actual = TextRenderer.CreateTextPath(text, font, size, 12.25f, 40.5f, aligns[a]);
                        var oracle = LegacyGlyphRun(text, font, size, new Vector2(12.25f, 40.5f), a);

                        // Assert: identical structure and coordinates
                        Assert.Equal(Describe(oracle), Describe(actual));
                    }
                }
            }
        }
    }

    /// <summary>
    ///     Proves that text every character of which the primary font covers is laid out and drawn
    ///     bit-identically to the code before the glyph fallback existed: the digest below was computed from
    ///     the pre-fallback implementation (the measured widths' raw bits and every drawn pixel byte).
    /// </summary>
    [Fact]
    [Trait("Category", "Platform")]
    public void TextRenderer_DrawText_LiberationOnlyText_IsBitIdenticalToPreFallbackDigest()
    {
        // Arrange: Liberation Sans and a text of kerning pairs, ligature-like pairs, accents, and the euro sign
        var font = FontChain.LoadDefault(serif: false, fixedPitch: false, bold: false, italic: false);
        const string text = "Hello, World! fi AVATAR \u00FC \u20AC";
        var surface = new Surface(420, 90);
        var context = new DrawingContext(surface);

        // Act: measure at two sizes and draw at two sizes and alignments
        var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var size in new[] { 13.5f, 24f })
        {
            hash.AppendData(BitConverter.GetBytes(TextRenderer.MeasureText(text, font, size).Width));
        }

        context.DrawText(text, 10f, 30f, TextAlign.Left, font, 24f, new Rgba32(0, 0, 0, 255));
        context.DrawText(text, 410f, 70f, TextAlign.Right, font, 13.5f, new Rgba32(200, 0, 0, 255));
        for (var y = 0; y < surface.Height; y++)
        {
            hash.AppendData(surface.GetRowSpanBytes(y));
        }

        // Assert: the digest frozen from the implementation before the fallback was added
        Assert.Equal(PreFallbackLiberationDigest, Convert.ToHexString(hash.GetHashAndReset()));
    }

    /// <summary>The SHA-256 digest of the Liberation-only layout, computed before the glyph fallback was added.</summary>
    private const string PreFallbackLiberationDigest = "CC642F62E82316DB1257F10B4409EA2BFD1CB1C072C9C37D4931141BF0176157";

    /// <summary>
    ///     Proves that a null text is rejected.
    /// </summary>
    [Fact]
    public void TextRenderer_CreateTextPath_NullText_ThrowsArgumentNullException()
    {
        // Arrange
        var font = NewFont();

        // Act / Assert
        Assert.Throws<ArgumentNullException>("text", () => TextRenderer.CreateTextPath(null!, font, 16f, 0f, 0f));
    }

    /// <summary>
    ///     Proves that a null font is rejected.
    /// </summary>
    [Fact]
    public void TextRenderer_CreateTextPath_NullFont_ThrowsArgumentNullException()
    {
        // Act / Assert
        Assert.Throws<ArgumentNullException>("font", () => TextRenderer.CreateTextPath("A", null!, 16f, 0f, 0f));
    }

    /// <summary>
    ///     Proves that a size that is not finite and positive is rejected.
    /// </summary>
    [Fact]
    public void TextRenderer_CreateTextPath_NonPositiveOrNonFiniteSize_ThrowsArgumentOutOfRangeException()
    {
        // Arrange
        var font = NewFont();

        // Act / Assert: zero, negative, NaN, and infinity
        foreach (var size in new[] { 0f, -16f, float.NaN, float.PositiveInfinity })
        {
            Assert.Throws<ArgumentOutOfRangeException>("size", () => TextRenderer.CreateTextPath("A", font, size, 0f, 0f));
        }
    }

    /// <summary>
    ///     Proves that an undefined alignment value is rejected.
    /// </summary>
    [Fact]
    public void TextRenderer_CreateTextPath_InvalidAlign_ThrowsArgumentOutOfRangeException()
    {
        // Arrange
        var font = NewFont();

        // Act / Assert
        Assert.Throws<ArgumentOutOfRangeException>("align", () => TextRenderer.CreateTextPath("A", font, 16f, 0f, 0f, (TextAlign)99));
    }

    /// <summary>
    ///     Counts the pixels with any coverage on a surface.
    /// </summary>
    /// <param name="surface">The surface.</param>
    /// <returns>The number of non-transparent pixels.</returns>
    private static int CountInk(Surface surface)
    {
        var count = 0;
        for (var y = 0; y < surface.Height; y++)
        {
            foreach (var px in surface.GetRowSpan(y))
            {
                if (px.A > 0)
                {
                    count++;
                }
            }
        }

        return count;
    }

    /// <summary>
    ///     Proves that a character the font lacks is measured with its fallback font's advance (scaled by that
    ///     font's own em size), not with the primary font's missing-glyph advance.
    /// </summary>
    [Theory]
    [InlineData(0x221D)]
    [InlineData(0x226B)]
    public void TextRenderer_MeasureText_CharacterMissingInPrimary_UsesFallbackAdvance(int codePoint)
    {
        // Arrange
        var primary = RealFont();
        var math = TrueTypeFont.Load(NotoMathFonts.Math);
        var text = char.ConvertFromUtf32(codePoint);
        var glyph = math.GetGlyphIndex(codePoint);

        // Act
        var width = TextRenderer.MeasureText(text, primary, 20f).Width;

        // Assert: Noto Sans Math is 1000 units per em, Liberation 2048
        Assert.Equal(math.GetAdvanceWidth(glyph) * (20f / math.UnitsPerEm), width);
        Assert.NotEqual(primary.GetAdvanceWidth(0) * (20f / primary.UnitsPerEm), width);
    }

    /// <summary>
    ///     Proves that a mixed run measures as the sum of its Liberation and fallback parts, with no kerning
    ///     across the two fonts.
    /// </summary>
    [Fact]
    public void TextRenderer_MeasureText_MixedRun_IsSumOfPartsWithoutCrossFontKerning()
    {
        // Arrange
        var font = RealFont();

        // Act
        var whole = TextRenderer.MeasureText("AV\u221DAV", font, 30f).Width;
        var parts = TextRenderer.MeasureText("AV", font, 30f).Width
            + TextRenderer.MeasureText("\u221D", font, 30f).Width
            + TextRenderer.MeasureText("AV", font, 30f).Width;

        // Assert
        Assert.Equal(parts, whole, 3);
    }

    /// <summary>
    ///     Proves that a fallback glyph is drawn as ink that differs from the font's missing-glyph box.
    /// </summary>
    [Fact]
    public void TextRenderer_DrawText_CharacterMissingInPrimary_DrawsFallbackGlyphNotNotdefBox()
    {
        // Arrange: draw the proportional-to sign and a character no font of the chain covers (the missing-glyph box)
        var font = RealFont();
        var black = new Rgba32(0, 0, 0, 255);
        var fallback = new Surface(64, 64);
        var box = new Surface(64, 64);

        // Act
        new DrawingContext(fallback).DrawText("\u221D", 10, 40, TextAlign.Left, font, 32f, black);
        new DrawingContext(box).DrawText("\uE000", 10, 40, TextAlign.Left, font, 32f, black);

        // Assert: both paint, and the fallback glyph is not the box
        Assert.True(CountInk(fallback) > 0);
        Assert.True(CountInk(box) > 0);
        var different = false;
        for (var y = 0; y < fallback.Height; y++)
        {
            different |= !fallback.GetRowSpanBytes(y).SequenceEqual(box.GetRowSpanBytes(y));
        }

        Assert.True(different, "the fallback glyph must not be the .notdef box");
        Assert.Empty(FontChain.FindMissing(font, "\u221D"));
    }

    /// <summary>
    ///     Proves that an emoji (which only Noto Emoji covers) and a symbol (which only the Noto Sans Symbols fonts
    ///     cover), drawn with a Liberation primary font, now render through the standard chain: the width is the
    ///     fallback font's advance, the text path has outlines, and the drawn ink is a real glyph and not the missing-glyph box.
    /// </summary>
    [Theory]
    [InlineData("\U0001F600", "Noto Emoji")]
    [InlineData("\u2705", "Noto Emoji")]
    [InlineData("\u2318", "Noto Sans Symbols 2")]
    [InlineData("\u2764", "Noto Sans Symbols 2")]
    public void TextRenderer_DrawText_EmojiOrSymbolMissingInLiberation_RendersGlyphFromChain(string text, string expectedFamily)
    {
        // Arrange: a Liberation Sans primary that has no glyph for the text, and the font that the chain gives for it
        var font = RealFont();
        var codePoint = char.ConvertToUtf32(text, 0);
        Assert.Equal(0, font.GetGlyphIndex(codePoint));
        var (fallback, fallbackGlyph) = FontChain.Resolve(font, codePoint);
        Assert.True(FontFaceCache.Shared.TryGetFace(fallback, out var fallbackFace));
        Assert.Equal(expectedFamily, fallbackFace.Family);
        var black = new Rgba32(0, 0, 0, 255);

        // Act
        var width = TextRenderer.MeasureText(text, font, 32f).Width;
        var path = TextRenderer.CreateTextPath(text, font, 32f, 10f, 40f);
        var drawn = new Surface(64, 64);
        new DrawingContext(drawn).DrawText(text, 10, 40, TextAlign.Left, font, 32f, black);
        var box = new Surface(64, 64);
        new DrawingContext(box).DrawText("\uE000", 10, 40, TextAlign.Left, font, 32f, black);

        // Assert: the advance of the fallback glyph (in its own units per em), outlines, ink, and not the box
        Assert.Equal(fallback.GetAdvanceWidth(fallbackGlyph) * (32f / fallback.UnitsPerEm), width, 3);
        Assert.NotEmpty(path.Subpaths);
        Assert.True(CountInk(drawn) > 0);
        Assert.Empty(FontChain.FindMissing(font, text));
        var different = false;
        for (var y = 0; y < drawn.Height; y++)
        {
            different |= !drawn.GetRowSpanBytes(y).SequenceEqual(box.GetRowSpanBytes(y));
        }

        Assert.True(different, "the chain glyph must not be the .notdef box");
    }

    /// <summary>
    ///     Proves that text that mixes Latin letters, an emoji and a symbol is measured and drawn as the sum of its
    ///     parts, each with the font that covers it.
    /// </summary>
    [Fact]
    public void TextRenderer_MeasureText_LatinEmojiAndSymbol_IsSumOfPartsFromTheChain()
    {
        // Arrange
        var font = RealFont();

        // Act
        var whole = TextRenderer.MeasureText("ab\U0001F600\u2318cd", font, 24f).Width;
        var parts = TextRenderer.MeasureText("ab", font, 24f).Width
            + TextRenderer.MeasureText("\U0001F600", font, 24f).Width
            + TextRenderer.MeasureText("\u2318", font, 24f).Width
            + TextRenderer.MeasureText("cd", font, 24f).Width;

        // Assert
        Assert.Equal(parts, whole, 3);
        Assert.True(TextRenderer.MeasureText("\U0001F600", font, 24f).Width > 0f);
    }

    /// <summary>
    ///     Proves that a character no font of the chain covers draws the primary font's missing-glyph outline.
    /// </summary>
    [Fact]
    public void TextRenderer_CreateTextPath_CharacterCoveredByNoFont_UsesPrimaryNotdefOutline()
    {
        // Arrange
        var font = RealFont();

        // Act
        var path = TextRenderer.CreateTextPath("\uE000", font, 2048f, 0f, 0f);

        // Assert: the box of the primary font, in its own scale (2048 units per em at size 2048)
        var notdef = font.GetGlyphOutline(0);
        Assert.Equal(notdef.Subpaths.Count, path.Subpaths.Count);
    }

    /// <summary>
    ///     Proves that measuring, drawing, and the text path agree for mixed text in every alignment: the
    ///     path's right edge never passes the measured width and a path anchored right ends at the anchor.
    /// </summary>
    [Theory]
    [InlineData(TextAlign.Left)]
    [InlineData(TextAlign.Center)]
    [InlineData(TextAlign.Right)]
    public void TextRenderer_CreateTextPath_MixedText_AgreesWithMeasureAndDraw(TextAlign align)
    {
        // Arrange
        var font = RealFont();
        const string text = "a \u221D b \u226B c";
        var width = TextRenderer.MeasureText(text, font, 24f).Width;
        var left = align switch { TextAlign.Center => 100f - width / 2f, TextAlign.Right => 100f - width, _ => 100f };

        // Act
        var path = TextRenderer.CreateTextPath(text, font, 24f, 100f, 40f, align);
        var bounds = path.GetBounds();
        var drawn = new Surface(260, 70);
        new DrawingContext(drawn).DrawText(text, 100f, 40f, align, font, 24f, new Rgba32(0, 0, 0, 255));
        var reference = new Surface(260, 70);
        new DrawingContext(reference).DrawText(text, left, 40f, TextAlign.Left, font, 24f, new Rgba32(0, 0, 0, 255));

        // Assert: the glyphs lie inside [left, left + width] (small side bearings), and drawing is
        // pixel-identical to a left-aligned draw at the computed start
        Assert.True(bounds.Left >= left - 2f, $"left {bounds.Left} < {left}");
        Assert.True(bounds.Right <= left + width + 2f, $"right {bounds.Right} > {left + width}");
        for (var y = 0; y < drawn.Height; y++)
        {
            Assert.True(drawn.GetRowSpanBytes(y).SequenceEqual(reference.GetRowSpanBytes(y)), $"Row {y} mismatch");
        }
    }

    /// <summary>
    ///     Proves that truncation never splits a fallback character and measures it with the fallback advance.
    /// </summary>
    [Fact]
    public void TextRenderer_TruncateToWidth_FallbackCharacters_UseFallbackAdvances()
    {
        // Arrange
        var font = RealFont();
        const string text = "\u221D\u226B\u221D\u226B";
        var budget = TextRenderer.MeasureText("\u221D\u226B\u2026", font, 20f).Width;

        // Act
        var result = TextRenderer.TruncateToWidth(text, font, 20f, budget);

        // Assert
        Assert.Equal("\u221D\u226B\u2026", result);
    }

    /// <summary>
    ///     Proves that an invisible variation selector, zero-width joiner, or bidirectional mark between two
    ///     letters takes no advance and does not break their kerning pair: the width equals the plain text's.
    /// </summary>
    [Theory]
    [InlineData("A\uFE0FA", "AA")]
    [InlineData("A\u200DA", "AA")]
    [InlineData("A\u200EA", "AA")]
    [InlineData("A\uFE0F\u200DA", "AA")]
    public void TextRenderer_MeasureText_VariationSelectorBetweenLetters_EqualsPlainText(string text, string plain)
    {
        // Arrange: the synthetic font kerns (A, A) by -50 and gives the missing glyph zero advance, so a
        // layout that drew .notdef would break the kerning pair (100) and one that kept it gives 95
        var font = NewFont();

        // Act
        var width = TextRenderer.MeasureText(text, font, 100f).Width;

        // Assert
        Assert.Equal(95f, width, 3);
        Assert.Equal(TextRenderer.MeasureText(plain, font, 100f).Width, width);
    }

    /// <summary>
    ///     Proves the same with a real font and a real kerning pair, with the exact same float result.
    /// </summary>
    [Theory]
    [InlineData("A\uFE0FV")]
    [InlineData("A\u200DV")]
    public void TextRenderer_MeasureText_RealKerningPairAcrossIgnorable_EqualsPlainText(string text)
    {
        // Arrange
        var font = RealFont();

        // Act
        var width = TextRenderer.MeasureText(text, font, 20f).Width;

        // Assert: exact equality, and the pair really kerns (narrower than the two advances)
        Assert.Equal(TextRenderer.MeasureText("AV", font, 20f).Width, width);
        Assert.True(width < (font.GetAdvanceWidth(font.GetGlyphIndex('A')) + font.GetAdvanceWidth(font.GetGlyphIndex('V'))) * (20f / font.UnitsPerEm));
    }

    /// <summary>
    ///     Proves that text of only ignorable characters has no width.
    /// </summary>
    [Fact]
    public void TextRenderer_MeasureText_OnlyIgnorableCharacters_IsZero()
    {
        // Act / Assert
        Assert.Equal(0f, TextRenderer.MeasureText("\uFE0F\u200D\u200B\u2060\uFEFF\u00AD", RealFont(), 20f).Width);
    }

    /// <summary>
    ///     Proves that a variation selector draws nothing (no missing-glyph box) and that a zero-width joiner
    ///     sequence between two emoji-range characters draws exactly the characters without a box in between.
    /// </summary>
    [Fact]
    public void TextRenderer_DrawText_VariationSelectorAndZwj_DrawNothing()
    {
        // Arrange
        var font = RealFont();
        var black = new Rgba32(0, 0, 0, 255);
        Assert.Empty(FontChain.FindMissing(font, "\u2764"));

        // Act
        var variation = DrawOnNewSurface("A\uFE0FA", font, black);
        var plain = DrawOnNewSurface("AA", font, black);
        var zwj = DrawOnNewSurface("\u2764\u200D\u2764", font, black);
        var zwjPlain = DrawOnNewSurface("\u2764\u2764", font, black);
        var zwjPath = TextRenderer.CreateTextPath("\u2764\u200D\u2764", font, 32f, 10f, 40f);
        var zwjPlainPath = TextRenderer.CreateTextPath("\u2764\u2764", font, 32f, 10f, 40f);

        // Assert: pixel-identical to the text without the invisible characters, with no .notdef subpaths
        Assert.True(CountInk(plain) > 0);
        Assert.True(CountInk(zwjPlain) > 0);
        for (var y = 0; y < plain.Height; y++)
        {
            Assert.True(variation.GetRowSpanBytes(y).SequenceEqual(plain.GetRowSpanBytes(y)), $"variation row {y}");
            Assert.True(zwj.GetRowSpanBytes(y).SequenceEqual(zwjPlain.GetRowSpanBytes(y)), $"zwj row {y}");
        }

        Assert.Equal(zwjPlainPath.Subpaths.Count, zwjPath.Subpaths.Count);
        Assert.Equal(
            TextRenderer.CreateTextPath("AA", font, 32f, 10f, 40f).Subpaths.Count,
            TextRenderer.CreateTextPath("A\uFE0FA", font, 32f, 10f, 40f).Subpaths.Count);
    }

    /// <summary>
    ///     Proves that truncation skips invisible characters exactly like measurement does.
    /// </summary>
    [Fact]
    public void TextRenderer_TruncateToWidth_IgnorableCharacters_TakeNoWidth()
    {
        // Arrange: a budget that fits exactly the plain text of two kerned pairs
        var font = RealFont();
        var budget = TextRenderer.MeasureText("AV" + "AV", font, 20f).Width;
        const string text = "A\uFE0FV\u200DAV";

        // Act
        var result = TextRenderer.TruncateToWidth(text, font, 20f, budget);

        // Assert: the whole text fits, ignorable characters included
        Assert.Equal(text, result);
    }

    /// <summary>
    ///     Draws text on a fresh 128 x 64 surface at a fixed position and size.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="font">The font.</param>
    /// <param name="color">The text color.</param>
    /// <returns>The drawn surface.</returns>
    private static Surface DrawOnNewSurface(string text, TrueTypeFont font, Rgba32 color)
    {
        var surface = new Surface(128, 64);
        new DrawingContext(surface).DrawText(text, 10, 40, TextAlign.Left, font, 32f, color);
        return surface;
    }

    /// <summary>
    ///     Proves that mixed-font layout is deterministic across repeated and concurrent runs.
    /// </summary>
    [Fact]
    public void TextRenderer_MeasureText_MixedText_IsDeterministicAcrossThreads()
    {
        // Arrange
        var font = RealFont();
        const string text = "a \u221D b \u226B c \uE000";
        var expectedWidth = TextRenderer.MeasureText(text, font, 17f).Width;
        var expectedPath = string.Join('|', Describe(TextRenderer.CreateTextPath(text, font, 17f, 3f, 20f)));
        var widths = new float[32];
        var paths = new string[32];

        // Act
        Parallel.For(0, widths.Length, i =>
        {
            widths[i] = TextRenderer.MeasureText(text, font, 17f).Width;
            paths[i] = string.Join('|', Describe(TextRenderer.CreateTextPath(text, font, 17f, 3f, 20f)));
        });

        // Assert
        Assert.All(widths, w => Assert.Equal(expectedWidth, w));
        Assert.All(paths, p => Assert.Equal(expectedPath, p));
    }

    /// <summary>
    ///     Loads Liberation Sans from the standard chain, a real font with kerning, used by the truncation tests.
    /// </summary>
    /// <returns>The font.</returns>
    private static TrueTypeFont RealFont() =>
        FontChain.LoadDefault(serif: false, fixedPitch: false, bold: false, italic: false);

    /// <summary>
    ///     Test-local copy of the truncation algorithm the chart renderer used before
    ///     <see cref="TextRenderer.TruncateToWidth"/> existed (cutting by UTF-16 unit, ASCII ellipsis,
    ///     empty result when nothing fits); the independent oracle for ASCII text.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="font">The font.</param>
    /// <param name="fontSize">The size in pixels.</param>
    /// <param name="maxWidth">The width budget.</param>
    /// <returns>The truncated text.</returns>
    private static string LegacyTruncateToFit(string text, TrueTypeFont font, float fontSize, float maxWidth)
    {
        if (maxWidth <= 0f)
        {
            return string.Empty;
        }

        if (TextRenderer.MeasureText(text, font, fontSize).Width <= maxWidth)
        {
            return text;
        }

        for (var length = text.Length - 1; length >= 0; length--)
        {
            var candidate = text[..length] + "...";
            if (TextRenderer.MeasureText(candidate, font, fontSize).Width <= maxWidth)
            {
                return candidate;
            }
        }

        return string.Empty;
    }

    /// <summary>
    ///     Proves that a text that fits (including exactly at the limit) is returned as the same instance.
    /// </summary>
    [Fact]
    public void TextRenderer_TruncateToWidth_TextFits_ReturnsTextUnchanged()
    {
        // Arrange: a text and a width budget equal to its measured width
        var font = RealFont();
        var text = new string('A', 3) + "bc";
        var width = TextRenderer.MeasureText(text, font, 14f).Width;

        // Act
        var exact = TextRenderer.TruncateToWidth(text, font, 14f, width, "...");
        var roomy = TextRenderer.TruncateToWidth(text, font, 14f, width + 100f, "...");

        // Assert
        Assert.Same(text, exact);
        Assert.Same(text, roomy);
    }

    /// <summary>
    ///     Proves that a too-wide text is cut to the longest beginning that, with the ellipsis, fits.
    /// </summary>
    [Fact]
    public void TextRenderer_TruncateToWidth_TextTooWide_ReturnsLongestPrefixPlusEllipsisThatFits()
    {
        // Arrange
        var font = RealFont();
        var text = "The quick brown fox jumps over the lazy dog";
        const float maxWidth = 120f;

        // Act
        var fitted = TextRenderer.TruncateToWidth(text, font, 14f, maxWidth, "...");

        // Assert: it fits, is a beginning of the text plus the ellipsis, and one more character would not fit
        Assert.EndsWith("...", fitted);
        var kept = fitted[..^3];
        Assert.StartsWith(kept, text, StringComparison.Ordinal);
        Assert.True(kept.Length > 0 && kept.Length < text.Length);
        Assert.True(TextRenderer.MeasureText(fitted, font, 14f).Width <= maxWidth);
        Assert.True(TextRenderer.MeasureText(text[..(kept.Length + 1)] + "...", font, 14f).Width > maxWidth);
    }

    /// <summary>
    ///     Proves that for ASCII text and the ASCII ellipsis the result equals the algorithm the chart
    ///     renderer used before the method existed, over a sweep of widths (including zero and negative).
    /// </summary>
    [Fact]
    public void TextRenderer_TruncateToWidth_AsciiEllipsis_MatchesLegacyChartsAlgorithmAcrossWidthSweep()
    {
        // Arrange: kerning-prone texts, an empty one, and a sweep of widths
        var font = RealFont();
        var texts = new[] { "AVATAR To Wa fi ffl Category label 2024", "Quarterly revenue (USD)", "W", string.Empty };

        foreach (var text in texts)
        {
            for (var maxWidth = -5f; maxWidth <= 400f; maxWidth += 3.7f)
            {
                // Act
                var actual = TextRenderer.TruncateToWidth(text, font, 12f, maxWidth, "...");
                var expected = LegacyTruncateToFit(text, font, 12f, maxWidth);

                // Assert
                Assert.Equal(expected, actual);
            }
        }
    }

    /// <summary>
    ///     Proves that an empty result is returned when not even the ellipsis fits.
    /// </summary>
    [Fact]
    public void TextRenderer_TruncateToWidth_EllipsisAloneDoesNotFit_ReturnsEmptyString()
    {
        // Arrange
        var font = RealFont();

        // Act
        var fitted = TextRenderer.TruncateToWidth("A long label", font, 14f, 1f, "...");

        // Assert
        Assert.Equal(string.Empty, fitted);
    }

    /// <summary>
    ///     Proves that an empty ellipsis gives a plain cut at the longest beginning that fits.
    /// </summary>
    [Fact]
    public void TextRenderer_TruncateToWidth_EmptyEllipsis_CutsWithoutSuffix()
    {
        // Arrange
        var font = RealFont();
        var text = "abcdefghijklmnopqrstuvwxyz";
        const float maxWidth = 60f;

        // Act
        var fitted = TextRenderer.TruncateToWidth(text, font, 14f, maxWidth, string.Empty);

        // Assert: a beginning of the text that fits, while one more character does not
        Assert.StartsWith(fitted, text, StringComparison.Ordinal);
        Assert.True(fitted.Length > 0 && fitted.Length < text.Length);
        Assert.True(TextRenderer.MeasureText(fitted, font, 14f).Width <= maxWidth);
        Assert.True(TextRenderer.MeasureText(text[..(fitted.Length + 1)], font, 14f).Width > maxWidth);
    }

    /// <summary>
    ///     Proves that a surrogate pair is never split: every shortened result is well-formed UTF-16.
    /// </summary>
    [Fact]
    public void TextRenderer_TruncateToWidth_SurrogatePair_IsNeverSplit()
    {
        // Arrange: astral characters (two UTF-16 units each) and a strict encoder that rejects a lone surrogate
        var font = RealFont();
        var text = string.Concat(Enumerable.Repeat("a\U0001F600", 20));
        var strict = new System.Text.UTF8Encoding(false, true);
        var shortened = 0;

        for (var maxWidth = 1f; maxWidth <= 300f; maxWidth += 2.3f)
        {
            // Act
            var fitted = TextRenderer.TruncateToWidth(text, font, 14f, maxWidth, "...");

            // Assert: encodes strictly; the kept beginning is a whole-character beginning of the text
            Assert.Equal(fitted, strict.GetString(strict.GetBytes(fitted)));
            if (fitted.EndsWith("...", StringComparison.Ordinal) && fitted.Length > 3)
            {
                Assert.StartsWith(fitted[..^3], text, StringComparison.Ordinal);
                shortened++;
            }
        }

        Assert.True(shortened > 10, "The sweep should have shortened the text for many widths.");
    }

    /// <summary>
    ///     Proves that a lone surrogate in the input becomes U+FFFD in a shortened result.
    /// </summary>
    [Fact]
    public void TextRenderer_TruncateToWidth_LoneSurrogate_IsNormalizedToReplacementCharacter()
    {
        // Arrange: a lone high surrogate at index 3, and a budget that exactly fits "abc" + replacement character + the ellipsis
        var font = RealFont();
        var text = "abc" + (char)0xD83D + " and the remaining words of the label";
        var expected = "abc" + Rune.ReplacementChar + "...";
        var maxWidth = TextRenderer.MeasureText(expected, font, 14f).Width;

        // Act
        var fitted = TextRenderer.TruncateToWidth(text, font, 14f, maxWidth, "...");

        // Assert
        Assert.Equal(expected, fitted);
    }

    /// <summary>
    ///     Proves that white space at the end of the kept beginning is not trimmed.
    /// </summary>
    [Fact]
    public void TextRenderer_TruncateToWidth_TrailingWhitespace_IsKeptInPrefix()
    {
        // Arrange: a budget that exactly fits "ab " + the ellipsis
        var font = RealFont();
        const string text = "ab cd ef gh ij kl";
        const string expected = "ab ...";
        var maxWidth = TextRenderer.MeasureText(expected, font, 14f).Width;

        // Act
        var fitted = TextRenderer.TruncateToWidth(text, font, 14f, maxWidth, "...");

        // Assert
        Assert.Equal(expected, fitted);
    }

    /// <summary>
    ///     Proves that the default ellipsis is the single character U+2026.
    /// </summary>
    [Fact]
    public void TextRenderer_TruncateToWidth_DefaultEllipsis_IsHorizontalEllipsisCharacter()
    {
        // Arrange
        var font = RealFont();
        const string text = "The quick brown fox jumps over the lazy dog";

        // Act
        var fitted = TextRenderer.TruncateToWidth(text, font, 14f, 100f);

        // Assert
        Assert.EndsWith("\u2026", fitted);
        Assert.True(TextRenderer.MeasureText(fitted, font, 14f).Width <= 100f);
    }

    /// <summary>
    ///     Proves that a NaN width budget never fits, so the result is empty.
    /// </summary>
    [Fact]
    public void TextRenderer_TruncateToWidth_NaNMaxWidth_ReturnsEmptyString()
    {
        // Arrange
        var font = RealFont();

        // Act
        var fitted = TextRenderer.TruncateToWidth("Some label", font, 14f, float.NaN, "...");

        // Assert
        Assert.Equal(string.Empty, fitted);
    }

    /// <summary>
    ///     Proves that a negative width budget never fits a non-empty text, so the result is empty.
    /// </summary>
    [Fact]
    public void TextRenderer_TruncateToWidth_NegativeMaxWidth_ReturnsEmptyString()
    {
        // Arrange
        var font = RealFont();

        // Act
        var fitted = TextRenderer.TruncateToWidth("Some label", font, 14f, -10f, "...");

        // Assert
        Assert.Equal(string.Empty, fitted);
    }

    /// <summary>
    ///     Proves that empty text is returned as empty text when the budget is not negative.
    /// </summary>
    [Fact]
    public void TextRenderer_TruncateToWidth_EmptyText_ReturnsEmptyString()
    {
        // Arrange
        var font = RealFont();

        // Act
        var atZero = TextRenderer.TruncateToWidth(string.Empty, font, 14f, 0f, "...");
        var wide = TextRenderer.TruncateToWidth(string.Empty, font, 14f, 100f);

        // Assert
        Assert.Equal(string.Empty, atZero);
        Assert.Equal(string.Empty, wide);
    }

    /// <summary>
    ///     Proves that a null text is rejected.
    /// </summary>
    [Fact]
    public void TextRenderer_TruncateToWidth_NullText_ThrowsArgumentNullException()
    {
        // Act / Assert
        Assert.Throws<ArgumentNullException>("text", () => TextRenderer.TruncateToWidth(null!, RealFont(), 14f, 50f));
    }

    /// <summary>
    ///     Proves that a null font is rejected.
    /// </summary>
    [Fact]
    public void TextRenderer_TruncateToWidth_NullFont_ThrowsArgumentNullException()
    {
        // Act / Assert
        Assert.Throws<ArgumentNullException>("font", () => TextRenderer.TruncateToWidth("abc", null!, 14f, 50f));
    }

    /// <summary>
    ///     Proves that a null ellipsis is rejected.
    /// </summary>
    [Fact]
    public void TextRenderer_TruncateToWidth_NullEllipsis_ThrowsArgumentNullException()
    {
        // Act / Assert
        Assert.Throws<ArgumentNullException>("ellipsis", () => TextRenderer.TruncateToWidth("abc", RealFont(), 14f, 50f, null!));
    }

    /// <summary>
    ///     Proves that a size that is not finite and positive is rejected even when the text would fit.
    /// </summary>
    [Fact]
    public void TextRenderer_TruncateToWidth_NonPositiveSize_ThrowsArgumentOutOfRangeException()
    {
        // Arrange
        var font = RealFont();

        // Act / Assert
        foreach (var size in new[] { 0f, -14f, float.NaN, float.PositiveInfinity })
        {
            Assert.Throws<ArgumentOutOfRangeException>("size", () => TextRenderer.TruncateToWidth("abc", font, size, 1000f));
        }
    }
}
