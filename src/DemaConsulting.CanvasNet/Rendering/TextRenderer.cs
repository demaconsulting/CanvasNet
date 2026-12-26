using System.Numerics;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Fonts;
using DemaConsulting.CanvasNet.Geometry;
using DemaConsulting.Fonts;
using Path = DemaConsulting.CanvasNet.Geometry.Path;

namespace DemaConsulting.CanvasNet.Rendering;

/// <summary>
///     Text measurement and rendering built on the <see cref="TrueTypeFont"/> outline-and-metrics
///     API. Every glyph outline is emitted as a transformed <see cref="Path"/> composed against
///     the target <see cref="DrawingContext"/>'s <see cref="DrawingContext.CurrentTransform"/>, so text follows
///     any transform (translate / rotate) already applied to the context.
/// </summary>
/// <remarks>
///     <para>
///     A character the chosen font has no glyph for (for example U+221D or U+226B in a Liberation font)
///     is taken from the standard fallback chain of DemaConsulting.Fonts (Liberation, Noto Sans, Noto Sans Math,
///     Noto Sans Symbols and Symbols 2, Noto Emoji, and Montserrat), per character, scaled by its own
///     font's em size; <see cref="MeasureText"/>, <see cref="DrawText"/>, <see cref="CreateTextPath"/>, and
///     <see cref="TruncateToWidth"/> all use the same placement, so they always agree. The fallback is
///     deterministic: it never consults an installed font, it follows the style of the chosen font where the
///     chain has that style, kerning is applied
///     only between glyphs of the same font, and ascent and descent stay those of the chosen font. A
///     character that no chain font covers draws the chosen font's missing-glyph box (the renderer has
///     no diagnostics channel; callers report it with the <c>FindMissing</c> of the DemaConsulting.Fonts
///     <c>GlyphFallback</c>). An
///     invisible character (the <c>GlyphFallback.IsIgnorable</c> of DemaConsulting.Fonts: variation selector, zero-width
///     joiner, bidirectional mark) is skipped: it takes no glyph and no advance and does not break
///     kerning between its neighbors. Text the chosen font covers completely is laid out exactly as it
///     was without the fallback.
///     </para>
/// </remarks>
public static class TextRenderer
{
    /// <summary>
    ///     Measures the layout metrics of a text run at the requested pixel size.
    /// </summary>
    /// <param name="text">The text to measure. Must not be <see langword="null"/>.</param>
    /// <param name="font">The font to measure with. Must not be <see langword="null"/>.</param>
    /// <param name="size">
    ///     The text size in pixels (mapping <c>UnitsPerEm</c> font design units to
    ///     <paramref name="size"/> local-space units). Must be finite and positive.
    /// </param>
    /// <returns>
    ///     The measured <see cref="TextMetrics"/>: total advance width including kerning,
    ///     ascender height, and descender depth — all scaled to <paramref name="size"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="text"/> or <paramref name="font"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="size"/> is not finite or is not positive.</exception>
    public static TextMetrics MeasureText(string text, TrueTypeFont font, float size)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(font);
        ValidateSize(size);

        // The width is the pen position after the last glyph of a run that starts at zero.
        var scale = size / font.UnitsPerEm;
        var width = 0f;
        foreach (var placement in EnumerateRun(text, font, size, 0f))
        {
            width = placement.Pen + placement.GlyphFont.GetAdvanceWidth(placement.GlyphIndex) * placement.Scale;
        }

        var ascent = font.Ascender * scale;
        // Descent is documented as the absolute value of the font descender: most fonts store
        // hhea.descender as a negative value (below the baseline), but the font loader preserves
        // whatever sign the font file uses as-is, so a bare negation would yield a negative
        // Descent for a (non-conformant) font whose raw descender happens to be positive.
        var descent = MathF.Abs(font.Descender * scale);
        return new TextMetrics(width, ascent, descent);
    }

    /// <summary>
    ///     Renders a text run onto <paramref name="context"/> at the given baseline anchor.
    /// </summary>
    /// <param name="context">The target drawing context. Must not be <see langword="null"/>.</param>
    /// <param name="text">The text to render. Must not be <see langword="null"/>.</param>
    /// <param name="x">The horizontal anchor coordinate, interpreted per <paramref name="align"/>.</param>
    /// <param name="y">The baseline y-coordinate. Glyphs extend upward from this line by their ascender height.</param>
    /// <param name="align">Horizontal alignment relative to <paramref name="x"/>.</param>
    /// <param name="font">The font to render with. Must not be <see langword="null"/>.</param>
    /// <param name="size">The text pixel size. Must be finite and positive.</param>
    /// <param name="color">The color to fill glyphs with.</param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="context"/>, <paramref name="text"/>, or <paramref name="font"/>
    ///     is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     Thrown when <paramref name="align"/> is not a defined <see cref="TextAlign"/> value,
    ///     or <paramref name="size"/> is not finite or is not positive.
    /// </exception>
    public static void DrawText(this DrawingContext context, string text, float x, float y, TextAlign align, TrueTypeFont font, float size, Rgba32 color)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(font);
        ValidateSize(size);
        ValidateAlign(align);

        var totalAdvance = MeasureText(text, font, size).Width;
        var alignOffset = AlignmentOffset(align, totalAdvance);

        foreach (var (outline, pen, scale) in EnumerateGlyphPlacements(text, font, size, x + alignOffset))
        {
            // Bake the glyph's local-space y-flip + font-units-to-pixel scale + baseline
            // translation, then compose the context's current transform on the outside so the
            // glyph inherits any translate/rotate the caller has already stacked. The scale is the
            // one of the font that supplied the glyph (a fallback font may have another em size).
            var glyphMatrix = Matrix3x2.CreateScale(scale, -scale) * Matrix3x2.CreateTranslation(pen, y) * context.CurrentTransform;
            var transformed = outline.Transform(glyphMatrix);
            Drawing.PathFiller.Fill(context.Surface, transformed, color);
        }
    }

    /// <summary>
    ///     Converts a text run into a single combined outline <see cref="Path"/> in the caller's own
    ///     coordinate space, ready to be transformed, filled, stroked, or used as a clip.
    /// </summary>
    /// <param name="text">The text to convert. Must not be <see langword="null"/>.</param>
    /// <param name="font">The font whose glyph outlines and metrics are used. Must not be <see langword="null"/>.</param>
    /// <param name="size">The text size in pixels. Must be finite and positive.</param>
    /// <param name="x">The horizontal anchor coordinate, interpreted per <paramref name="align"/>.</param>
    /// <param name="y">The baseline y-coordinate. Glyphs extend upward (toward smaller y) from this line.</param>
    /// <param name="align">Horizontal alignment relative to <paramref name="x"/>; defaults to <see cref="TextAlign.Left"/>.</param>
    /// <returns>
    ///     One path holding the outlines of every glyph with contour data, in y-down coordinates with
    ///     no canvas transform applied; <see cref="Path.Empty"/> when the text is empty or no glyph has
    ///     contours (for example whitespace only).
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="text"/> or <paramref name="font"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     Thrown when <paramref name="size"/> is not finite or is not positive, or <paramref name="align"/>
    ///     is not a defined <see cref="TextAlign"/> value.
    /// </exception>
    /// <remarks>
    ///     <para>
    ///     Exists for callers that need the text as geometry instead of pixels: a vector renderer that
    ///     applies its own accumulated transform later, builds a clip or mask from text, or strokes the
    ///     glyph outlines. Pen advance, kerning, alignment, glyph fallback, and the y-flip are exactly those of
    ///     <see cref="DrawText"/> and <see cref="MeasureText"/> (the same glyph-placement code runs for
    ///     all three), so <c>CreateTextPath</c> followed by a fill matches the drawn text.
    ///     </para>
    ///     <para>
    ///     The glyphs are merged into one path, so overlapping glyphs are filled as one shape under the
    ///     caller's fill rule rather than composited one after another as <see cref="DrawText"/> does.
    ///     Pure function: no shared state is touched, so it is safe for concurrent use.
    ///     </para>
    /// </remarks>
    public static Path CreateTextPath(string text, TrueTypeFont font, float size, float x, float y, TextAlign align = TextAlign.Left)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(font);
        ValidateSize(size);
        ValidateAlign(align);

        var totalAdvance = MeasureText(text, font, size).Width;
        var alignOffset = AlignmentOffset(align, totalAdvance);

        // Every glyph is appended to one builder so the run becomes a single path without an
        // intermediate Path per glyph.
        var builder = new PathBuilder();
        foreach (var (outline, pen, scale) in EnumerateGlyphPlacements(text, font, size, x + alignOffset))
        {
            // The font's outline is Y-up in design units; flipping the y scale maps it into
            // Y-down space in the same step as scaling to pixels and moving the origin to the pen.
            builder.AppendPath(outline, Matrix3x2.CreateScale(scale, -scale) * Matrix3x2.CreateTranslation(pen, y));
        }

        return builder.Build();
    }

    /// <summary>
    ///     Shortens a text run so that it fits a width, replacing the removed end with an ellipsis.
    /// </summary>
    /// <param name="text">The text to fit. Must not be <see langword="null"/>.</param>
    /// <param name="font">The font the text is measured with. Must not be <see langword="null"/>.</param>
    /// <param name="size">The text size in pixels. Must be finite and positive.</param>
    /// <param name="maxWidth">The largest allowed advance width in pixels. A <see cref="float.NaN"/> or negative value never fits.</param>
    /// <param name="ellipsis">
    ///     The text that marks the removed end; defaults to the single character U+2026. May be empty (a plain
    ///     cut) but must not be <see langword="null"/>. It is measured with the font like any other text.
    /// </param>
    /// <returns>
    ///     <paramref name="text"/> itself when its measured width is at most <paramref name="maxWidth"/>;
    ///     otherwise the longest beginning of the text, cut at a whole character, that followed by
    ///     <paramref name="ellipsis"/> measures at most <paramref name="maxWidth"/>; otherwise
    ///     <see cref="string.Empty"/> when not even the ellipsis alone fits.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="text"/>, <paramref name="font"/>, or <paramref name="ellipsis"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="size"/> is not finite or is not positive.</exception>
    /// <remarks>
    ///     <para>
    ///     Exists so charts, labels, and sheets share one correct truncation rule instead of each
    ///     keeping its own copy. The cut is made between Unicode scalar values (runes): a surrogate pair
    ///     is never split, and a lone surrogate in the input becomes U+FFFD in a shortened result, so a
    ///     shortened result is always well-formed UTF-16. Trailing white space of the kept beginning is
    ///     not trimmed.
    ///     </para>
    ///     <para>
    ///     Beginnings are tried from longest to shortest in a linear scan, and the first that fits wins.
    ///     A binary search would be faster but wrong: kerning makes the measured width of a beginning
    ///     non-monotonic in its length, so only the scan returns the longest beginning that fits. The cost
    ///     is quadratic in the text length, which is acceptable for labels. A text that already fits is
    ///     returned (the same instance) without measuring any candidate. Pure function; safe for
    ///     concurrent use.
    ///     </para>
    /// </remarks>
    public static string TruncateToWidth(string text, TrueTypeFont font, float size, float maxWidth, string ellipsis = "\u2026")
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(font);
        ArgumentNullException.ThrowIfNull(ellipsis);
        ValidateSize(size);

        // The whole text fits: nothing to cut.
        if (MeasureText(text, font, size).Width <= maxWidth)
        {
            return text;
        }

        // Normalize to whole runes and remember where each rune ends, so a candidate beginning
        // is a slice that can never end inside a surrogate pair.
        var normalized = new System.Text.StringBuilder(text.Length);
        var ends = new List<int>(text.Length);
        foreach (var rune in text.EnumerateRunes())
        {
            normalized.Append(rune);
            ends.Add(normalized.Length);
        }

        var whole = normalized.ToString();

        // Longest beginning first; a beginning of zero runes is the ellipsis alone.
        for (var keep = ends.Count - 1; keep >= 0; keep--)
        {
            var length = keep == 0 ? 0 : ends[keep - 1];
            var candidate = string.Concat(whole.AsSpan(0, length), ellipsis);
            if (MeasureText(candidate, font, size).Width <= maxWidth)
            {
                return candidate;
            }
        }

        return string.Empty;
    }

    /// <summary>
    ///     Walks a text run exactly as <see cref="MeasureText"/> measures it and yields, for every
    ///     glyph that has contour data, its outline, the pen position it is placed at, and the scale
    ///     to draw it with.
    /// </summary>
    /// <param name="text">The text to walk.</param>
    /// <param name="font">The primary font; see <see cref="EnumerateRun"/>.</param>
    /// <param name="size">The text size in pixels.</param>
    /// <param name="startPen">The pen x-position before the first glyph, with any alignment shift applied.</param>
    /// <returns>
    ///     The outline, pen x-position, and design-units-to-pixel scale of each glyph with at least one
    ///     subpath, in text order.
    /// </returns>
    /// <remarks>
    ///     Filters <see cref="EnumerateRun"/>, the single home of the rune iteration, glyph fallback,
    ///     kerning-before-advance order, and float accumulation order, so <see cref="MeasureText"/>,
    ///     <see cref="DrawText"/> and <see cref="CreateTextPath"/> cannot drift apart. Glyphs without
    ///     outlines (spaces) still advance the pen and take part in kerning.
    /// </remarks>
    private static IEnumerable<(Path Outline, float Pen, float Scale)> EnumerateGlyphPlacements(string text, TrueTypeFont font, float size, float startPen)
    {
        foreach (var placement in EnumerateRun(text, font, size, startPen))
        {
            var outline = placement.GlyphFont.GetGlyphOutline(placement.GlyphIndex);
            if (outline.Subpaths.Count > 0)
            {
                yield return (outline, placement.Pen, placement.Scale);
            }
        }
    }

    /// <summary>
    ///     Walks every character of a text run and yields, in text order, the font and glyph that draw it,
    ///     the scale of that font, and the pen position the glyph is placed at.
    /// </summary>
    /// <param name="text">The text to walk.</param>
    /// <param name="font">
    ///     The primary font. A character it has no glyph for is looked up in the fallback chain of
    ///     DemaConsulting.Fonts (<see cref="FontChain"/>); a character no font covers uses the primary font's missing glyph.
    /// </param>
    /// <param name="size">The text size in pixels.</param>
    /// <param name="startPen">The pen x-position before the first glyph.</param>
    /// <returns>
    ///     For each glyph: the font that supplies it, its glyph index, the scale <c>size / UnitsPerEm</c> of
    ///     that font (a fallback font may have a different em size), and the pen x-position of the glyph
    ///     after kerning with the previous glyph has been applied.
    /// </returns>
    /// <remarks>
    ///     Kerning is applied only between two consecutive glyphs of the same font, since glyph indices of
    ///     different fonts are unrelated. For text the primary font covers completely, the arithmetic
    ///     (kerning before advance, one accumulation order) is that of a single-font run, so the result
    ///     is bit-identical to the layout before fallback existed. Ascent and descent are always those of
    ///     the primary font. A character for which <see cref="GlyphFallback.IsIgnorable"/> is true is
    ///     skipped entirely: no glyph, no advance, and the kerning pair around it is preserved.
    /// </remarks>
    private static IEnumerable<(TrueTypeFont GlyphFont, int GlyphIndex, float Scale, float Pen)> EnumerateRun(string text, TrueTypeFont font, float size, float startPen)
    {
        var pen = startPen;
        TrueTypeFont? previousFont = null;
        var previousGlyph = 0;

        // An invisible zero-width character (variation selector, joiner, bidirectional mark) takes no glyph and
        // no advance; filtering it out before the previous-glyph state is touched keeps the kerning pair
        // on either side of it intact.
        foreach (var codePoint in text.EnumerateRunes().Select(rune => rune.Value).Where(value => !GlyphFallback.IsIgnorable(value)))
        {
            var (glyphFont, glyphIndex) = FontChain.Resolve(font, codePoint);
            var scale = size / glyphFont.UnitsPerEm;
            if (ReferenceEquals(previousFont, glyphFont))
            {
                pen += glyphFont.GetKerning(previousGlyph, glyphIndex) * scale;
            }

            yield return (glyphFont, glyphIndex, scale, pen);

            pen += glyphFont.GetAdvanceWidth(glyphIndex) * scale;
            previousFont = glyphFont;
            previousGlyph = glyphIndex;
        }
    }

    /// <summary>
    ///     Computes the shift applied to the pen start so a run of the given width is aligned
    ///     relative to its anchor.
    /// </summary>
    /// <param name="align">The alignment; any value other than center or right means left.</param>
    /// <param name="totalAdvance">The measured advance width of the run.</param>
    /// <returns>Zero for left, minus half the width for center, minus the full width for right.</returns>
    private static float AlignmentOffset(TextAlign align, float totalAdvance) =>
        align switch
        {
            TextAlign.Center => -totalAdvance / 2f,
            TextAlign.Right => -totalAdvance,
            _ => 0f,
        };

    /// <summary>
    ///     Rejects an alignment that is not a defined <see cref="TextAlign"/> value.
    /// </summary>
    /// <param name="align">The alignment to check.</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="align"/> is not defined.</exception>
    private static void ValidateAlign(TextAlign align)
    {
        if (!Enum.IsDefined(align))
        {
            throw new ArgumentOutOfRangeException(nameof(align), align, "Alignment must be a defined TextAlign value.");
        }
    }

    /// <summary>
    ///     Rejects a text size that is not a finite, positive number.
    /// </summary>
    /// <param name="size">The size to check.</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="size"/> is not finite or not positive.</exception>
    private static void ValidateSize(float size)
    {
        if (!float.IsFinite(size) || size <= 0f)
        {
            throw new ArgumentOutOfRangeException(nameof(size), size, "Size must be a finite, positive value.");
        }
    }
}
