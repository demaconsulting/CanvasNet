using System.Globalization;
using System.Numerics;
using System.Text;
using DemaConsulting.CanvasNet.Fonts;
using DemaConsulting.CanvasNet.Geometry;
using Path = DemaConsulting.CanvasNet.Geometry.Path;

namespace DemaConsulting.CanvasNet.Svg.ModelRenderer;

// SvgRenderSupport.TextLayout.cs - the layout of a text element as styled, positioned runs.
//
// A text element's content is a tree of tspan and a elements around character data. The layout follows the SVG 2
// "text layout" steps, simplified to horizontal text:
//
//   1. Collect the addressable characters in document order. Each tspan/a gets its own cascaded state from
//      ApplyPresentationAttributes (presentation attributes, style attribute and stylesheet rules), and title, desc and
//      metadata are not content. White space follows CSS 'white-space: normal' as browsers do (tab, CR and LF become a
//      space, spaces collapse across element boundaries, and the whole text is trimmed), or, under xml:space="preserve",
//      only maps tab, CR and LF to a space.
//   2. Resolve the x, y, dx and dy lists of the text and of every tspan per character; a descendant's entry overrides
//      its ancestor's.
//   3. Place runs: an absolute x or y starts a new text chunk, dx/dy move the pen (a dy persists for the following text),
//      and consecutive characters of the same element without their own position form one run. A run with
//      letter-spacing or word-spacing is walked grapheme cluster by grapheme cluster: the letter spacing follows every
//      cluster (the last one too) and the word spacing every space and no-break space, on top of the kerned advance.
//   4. Anchor each chunk by the text-anchor of its first character; the chunk width includes the spacing after its last
//      character, as in browsers. A chunk of a single run without spacing is laid out with exactly the arithmetic a
//      plain text always used, so text without tspan, position lists or spacing draws exactly as before.
//
// Rendering, the filter bounds pre-pass and clip-path text all use this one layout, so they always agree.
internal static partial class SvgRenderSupport
{

    /// <summary>
    ///     One addressable character of a text.
    /// </summary>
    /// <param name="Value">The UTF-16 code unit, with tab, CR and LF already mapped to a space.</param>
    /// <param name="Span">The index of the character's innermost element in <c>TextContent.Spans</c>.</param>
    /// <param name="Collapsible"><see langword="true"/> for a space that white-space processing may remove.</param>
    internal readonly record struct TextCharacter(char Value, int Span, bool Collapsible);

    /// <summary>
    ///     The resolved per-character positions of a text: an absolute <c>x</c>/<c>y</c> and a relative <c>dx</c>/<c>dy</c>,
    ///     each <see langword="null"/> where no list addresses the character.
    /// </summary>
    /// <param name="X">The absolute x positions.</param>
    /// <param name="Y">The absolute y positions.</param>
    /// <param name="Dx">The relative x shifts.</param>
    /// <param name="Dy">The relative y shifts.</param>
    internal sealed record CharacterPositions(float?[] X, float?[] Y, float?[] Dx, float?[] Dy)
    {
        /// <summary>Determines whether any list addresses a character, which then starts a new run.</summary>
        /// <param name="index">The character index.</param>
        /// <returns><see langword="true"/> when the character has its own position or shift.</returns>
        public bool HasAny(int index) => X[index].HasValue || Y[index].HasValue || Dx[index].HasValue || Dy[index].HasValue;
    }

    /// <summary>
    ///     A run being placed in a chunk, before the chunk is anchored.
    /// </summary>
    /// <param name="Text">The run's characters.</param>
    /// <param name="Span">The index of the run's element in the span list.</param>
    /// <param name="Font">The run's resolved font.</param>
    /// <param name="Pen">The pen position of the run's first character, before anchoring and baseline shift.</param>
    /// <param name="LetterSpacing">The run's resolved <c>letter-spacing</c> in user units; 0 for none.</param>
    /// <param name="WordSpacing">The run's resolved <c>word-spacing</c> in user units; 0 for none.</param>
    private readonly record struct PendingRun(
        string Text, int Span, TrueTypeFont Font, Vector2 Pen, float LetterSpacing, float WordSpacing)
    {
        /// <summary>Gets a value indicating whether the run has letter or word spacing to lay out.</summary>
        public bool IsSpaced => LetterSpacing != 0f || WordSpacing != 0f;
    }

    /// <summary>
    ///     A computed <c>letter-spacing</c> or <c>word-spacing</c> value: a length plus a fraction of the font size.
    /// </summary>
    /// <remarks>
    ///     A plain percentage is kept as a fraction, so it is inherited as a percentage and resolved with the font size of
    ///     each character, as browsers do (<c>50%</c> on a group of 10 px font size spaces its 20 px text by 10). Every
    ///     other value - a number, a length, <c>em</c>, or a <c>calc()</c> expression - is resolved at the element that
    ///     declares it and inherited as a length; a <c>calc()</c> that mixes in a percentage therefore resolves the
    ///     percentage with the declaring element's font size (a documented approximation). The default value is zero
    ///     (<c>normal</c>).
    /// </remarks>
    /// <param name="Length">The length part, in user units.</param>
    /// <param name="FontSizeFraction">The part relative to the font size (0.5 for <c>50%</c>).</param>
    internal readonly record struct TextSpacing(float Length, float FontSizeFraction)
    {
        /// <summary>Resolves the spacing for a character of the given font size.</summary>
        /// <param name="fontSize">The character's font size, in user units.</param>
        /// <returns>The spacing in user units; may be negative.</returns>
        public float Resolve(float fontSize) => Length + (FontSizeFraction * fontSize);
    }

    /// <summary>
    ///     Appends the characters of one character-data run to a text, applying white-space processing; the plain-value
    ///     core used by the model renderer.
    /// </summary>
    /// <param name="characters">The characters collected so far.</param>
    /// <param name="value">The raw character data.</param>
    /// <param name="spanIndex">The index of the innermost element the data belongs to.</param>
    /// <param name="preserve"><see langword="true"/> under <c>xml:space="preserve"</c>.</param>
    internal static void AppendTextCharacters(List<TextCharacter> characters, string value, int spanIndex, bool preserve)
    {
        foreach (var raw in value)
        {
            var c = raw is '\t' or '\n' or '\r' ? ' ' : raw;
            var collapsible = c == ' ' && !preserve;

            // A collapsible space is dropped at the start of the text and after another space
            if (collapsible && (characters.Count == 0 || characters[^1].Value == ' '))
            {
                continue;
            }

            characters.Add(new TextCharacter(c, spanIndex, collapsible));
        }
    }

    /// <summary>Removes the collapsible spaces at the end of a text's characters.</summary>
    /// <param name="characters">The characters; trimmed in place.</param>
    /// <returns>The remaining number of characters.</returns>
    internal static int TrimTrailingCollapsibleSpaces(List<TextCharacter> characters)
    {
        var count = characters.Count;
        while (count > 0 && characters[count - 1].Collapsible)
        {
            count--;
        }

        if (count != characters.Count)
        {
            characters.RemoveRange(count, characters.Count - count);
        }

        return count;
    }

    /// <summary>The layout facts of one text content element that placing its runs needs.</summary>
    /// <param name="FontSize">The font size in user units.</param>
    /// <param name="Anchor">The <c>text-anchor</c>.</param>
    /// <param name="BaselineShift">The accumulated baseline shift in user units, positive up.</param>
    /// <param name="LetterSpacing">The computed <c>letter-spacing</c>.</param>
    /// <param name="WordSpacing">The computed <c>word-spacing</c>.</param>
    internal readonly record struct TextSpanLayout(float FontSize, TextAnchor Anchor, float BaselineShift, TextSpacing LetterSpacing, TextSpacing WordSpacing);

    /// <summary>One laid-out run: its glyph outlines and the content element it belongs to.</summary>
    /// <param name="Path">The glyph outlines in the text's local space; never empty.</param>
    /// <param name="Span">The index of the run's innermost element in the span list.</param>
    internal readonly record struct PlacedTextRun(Path Path, int Span);

    /// <summary>
    ///     Places the runs of a text and anchors each text chunk, the plain-value core used by
    ///     the model renderer.
    /// </summary>
    /// <param name="characters">The addressable characters; at least one.</param>
    /// <param name="spans">The layout facts of each content element, indexed by <see cref="TextCharacter.Span"/>.</param>
    /// <param name="positions">The per-character positions.</param>
    /// <param name="fontOf">Resolves the font of a content element.</param>
    /// <param name="reportMissingGlyphs">Reports a run's characters no font has a glyph for, or <see langword="null"/> when nothing is reported.</param>
    /// <param name="reportNegativeFontSize">Reports a run that is not drawn for its negative font size, or <see langword="null"/> when nothing is reported.</param>
    /// <returns>The runs that have glyph outlines.</returns>
    internal static List<PlacedTextRun> PlaceTextRunsCore(
        IReadOnlyList<TextCharacter> characters,
        IReadOnlyList<TextSpanLayout> spans,
        CharacterPositions positions,
        Func<int, TrueTypeFont> fontOf,
        Action<TrueTypeFont, string>? reportMissingGlyphs,
        Action<string>? reportNegativeFontSize)
    {
        var buffer = new char[characters.Count];
        for (var i = 0; i < buffer.Length; i++)
        {
            buffer[i] = characters[i].Value;
        }

        var runs = new List<PlacedTextRun>();
        var chunk = new List<PendingRun>();
        var pen = Vector2.Zero;
        var chunkStart = 0f;
        var index = 0;
        while (index < buffer.Length)
        {
            // An absolute position starts a new text chunk (the first character always does); the shift follows
            if (index == 0 || positions.X[index].HasValue || positions.Y[index].HasValue)
            {
                AnchorTextChunk(chunk, spans, chunkStart, pen.X, runs);
                pen = new Vector2(positions.X[index] ?? pen.X, positions.Y[index] ?? pen.Y);
                pen = new Vector2(pen.X + (positions.Dx[index] ?? 0f), pen.Y + (positions.Dy[index] ?? 0f));
                chunkStart = pen.X;
            }
            else
            {
                pen = new Vector2(pen.X + (positions.Dx[index] ?? 0f), pen.Y + (positions.Dy[index] ?? 0f));
            }

            // The run extends over the following characters of the same element that have no position of their own;
            // the low half of a surrogate pair always stays with its high half
            var spanIndex = characters[index].Span;
            var end = index + 1;
            while (end < buffer.Length &&
                   ((char.IsLowSurrogate(buffer[end]) && char.IsHighSurrogate(buffer[end - 1])) ||
                    (characters[end].Span == spanIndex && !positions.HasAny(end))))
            {
                end++;
            }

            var span = spans[spanIndex];
            var runText = new string(buffer, index, end - index);
            var font = fontOf(spanIndex);
            var size = span.FontSize;
            if (size > 0f && float.IsFinite(size))
            {
                // Spacing resolves with the run's own font size (a percentage is relative to it); without spacing the
                // run advances by exactly the whole-run measure a plain text always used
                var letterSpacing = span.LetterSpacing.Resolve(size);
                var wordSpacing = span.WordSpacing.Resolve(size);
                var run = new PendingRun(runText, spanIndex, font, pen, letterSpacing, wordSpacing);
                chunk.Add(run);
                var advance = run.IsSpaced
                    ? LayOutSpacedRun(runText, font, size, letterSpacing, wordSpacing, null, Vector2.Zero)
                    : Rendering.TextRenderer.MeasureText(runText, font, size).Width;
                pen = new Vector2(pen.X + advance, pen.Y);
                reportMissingGlyphs?.Invoke(font, runText);
            }
            else
            {
                chunk.Add(new PendingRun(runText, spanIndex, font, pen, 0f, 0f));
                if (size != 0f && reportNegativeFontSize is not null && !string.IsNullOrWhiteSpace(runText))
                {
                    reportNegativeFontSize(runText);
                }
            }

            index = end;
        }

        AnchorTextChunk(chunk, spans, chunkStart, pen.X, runs);
        return runs;
    }

    /// <summary>
    ///     Lays out a run with <c>letter-spacing</c> or <c>word-spacing</c> grapheme cluster by grapheme cluster, and
    ///     optionally outlines it.
    /// </summary>
    /// <param name="text">The run's characters; not empty.</param>
    /// <param name="font">The run's resolved font.</param>
    /// <param name="size">The run's font size; positive and finite.</param>
    /// <param name="letterSpacing">The spacing added after every grapheme cluster, in user units; may be negative.</param>
    /// <param name="wordSpacing">The spacing added after every word separator, in user units; may be negative.</param>
    /// <param name="builder">The builder to append the glyph outlines to, or <see langword="null"/> to only measure.</param>
    /// <param name="origin">The pen position of the run's first character, used when outlining.</param>
    /// <returns>The run's advance, including the spacing after its last cluster.</returns>
    /// <remarks>
    ///     CSS Text 3 adds the letter spacing after every typographic character unit - a grapheme cluster, so a base and
    ///     its combining marks, a surrogate pair and an emoji sequence each take it once - the last one included, and the
    ///     word spacing after every word separator character (space, no-break space and the few script-specific word
    ///     separators); a space takes both. Edge does exactly this. The font's kerning is kept: the advance of a cluster is
    ///     the measure of the cluster and the next one together minus the measure of the next one alone, which is its
    ///     kerned advance as <c>Rendering.TextRenderer</c> places it (glyph fallback included); the last cluster advances
    ///     by its own measure. The renderer has no ligature shaping, so there are no ligatures to disable. The work is
    ///     linear: two measures per cluster, plus one outline per cluster when drawing.
    /// </remarks>
    private static float LayOutSpacedRun(
        string text, TrueTypeFont font, float size, float letterSpacing, float wordSpacing, PathBuilder? builder, Vector2 origin)
    {
        var pen = 0f;
        var start = 0;
        var length = StringInfo.GetNextTextElementLength(text.AsSpan());
        float? measured = null;
        while (length > 0)
        {
            // The kerned advance: the cluster with its successor, less the successor alone (kept for the next cluster);
            // the last cluster advances by its own measure
            var cluster = text.Substring(start, length);
            var nextStart = start + length;
            var nextLength = StringInfo.GetNextTextElementLength(text.AsSpan(nextStart));
            float advance;
            if (nextLength > 0)
            {
                var nextWidth = Rendering.TextRenderer.MeasureText(text.Substring(nextStart, nextLength), font, size).Width;
                advance = Rendering.TextRenderer.MeasureText(text.Substring(start, length + nextLength), font, size).Width - nextWidth;
                measured = nextWidth;
            }
            else
            {
                advance = measured ?? Rendering.TextRenderer.MeasureText(cluster, font, size).Width;
            }

            builder?.AppendPath(Rendering.TextRenderer.CreateTextPath(cluster, font, size, origin.X + pen, origin.Y));

            // The spacing follows every cluster, the last one too; a word separator also takes the word spacing
            pen += advance + letterSpacing;
            if (IsWordSeparator(cluster))
            {
                pen += wordSpacing;
            }

            start = nextStart;
            length = nextLength;
        }

        return pen;
    }

    /// <summary>
    ///     Determines whether a grapheme cluster starts with a CSS word separator character, the characters
    ///     <c>word-spacing</c> applies to.
    /// </summary>
    /// <param name="cluster">The cluster; not empty.</param>
    /// <returns>
    ///     <see langword="true"/> for U+0020 space, U+00A0 no-break space, U+1361 Ethiopic word space, U+10100/U+10101
    ///     Aegean word separators, U+1039F Ugaritic word divider and U+1091F Phoenician word separator (CSS Text 3);
    ///     other spaces such as U+2002 en space are not word separators, as in Edge.
    /// </returns>
    private static bool IsWordSeparator(string cluster)
    {
        Rune.DecodeFromUtf16(cluster, out var rune, out _);
        return rune.Value is 0x20 or 0xA0 or 0x1361 or 0x10100 or 0x10101 or 0x1039F or 0x1091F;
    }

    /// <summary>
    ///     Anchors the runs of one text chunk by the <c>text-anchor</c> of its first character and outlines them.
    /// </summary>
    /// <param name="chunk">The chunk's runs; cleared on return.</param>
    /// <param name="spans">The layout facts of each content element.</param>
    /// <param name="chunkStart">The pen x of the chunk's first character.</param>
    /// <param name="chunkEnd">The pen x after the chunk's last character.</param>
    /// <param name="runs">The laid-out runs to append to.</param>
    /// <remarks>
    ///     A chunk of one run without spacing is outlined by <see cref="BuildGlyphRunPath"/> with the anchor as its
    ///     alignment: the very arithmetic a plain text always used, so such text draws exactly as before. Any other chunk
    ///     is shifted by its whole advance (including <c>dx</c> shifts inside it and the spacing after its last character,
    ///     as Edge anchors it) and each run is outlined from its own pen position, a spaced run cluster by cluster
    ///     (<see cref="LayOutSpacedRun"/>).
    /// </remarks>
    private static void AnchorTextChunk(List<PendingRun> chunk, IReadOnlyList<TextSpanLayout> spans, float chunkStart, float chunkEnd, List<PlacedTextRun> runs)
    {
        if (chunk.Count == 0)
        {
            return;
        }

        var anchor = spans[chunk[0].Span].Anchor;
        var width = chunkEnd - chunkStart;
        var plain = chunk.Count == 1 && !chunk[0].IsSpaced;
        var offset = plain
            ? 0f
            : anchor switch
            {
                TextAnchor.Middle => -width / 2f,
                TextAnchor.End => -width,
                _ => 0f
            };
        var align = plain ? anchor : TextAnchor.Start;

        foreach (var run in chunk)
        {
            var span = spans[run.Span];
            var origin = new Vector2(run.Pen.X + offset, run.Pen.Y - span.BaselineShift);
            Path path;
            if (run.IsSpaced)
            {
                var builder = new PathBuilder();
                LayOutSpacedRun(run.Text, run.Font, span.FontSize, run.LetterSpacing, run.WordSpacing, builder, origin);
                path = builder.Build();
            }
            else
            {
                path = BuildGlyphRunPath(run.Text, run.Font, span.FontSize, align, origin);
            }

            if (path.Subpaths.Count > 0)
            {
                runs.Add(new PlacedTextRun(path, run.Span));
            }
        }

        chunk.Clear();
    }

    /// <summary>
    ///     Determines whether a text property value asks for something other than its default.
    /// </summary>
    /// <param name="value">The resolved value, or <see langword="null"/> when absent.</param>
    /// <param name="defaults">The keywords that mean the default (matched ASCII case-insensitively).</param>
    /// <returns>
    ///     <see langword="false"/> when absent, blank, a CSS-wide keyword, or one of <paramref name="defaults"/>;
    ///     otherwise <see langword="true"/>.
    /// </returns>
    internal static bool IsUnsupportedTextValue(string? value, params ReadOnlySpan<string> defaults)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed) || ParseCssWideKeyword(trimmed) != CssWideKeyword.None)
        {
            return false;
        }

        foreach (var keyword in defaults)
        {
            if (trimmed.Equals(keyword, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    ///     Resolves the cascaded <c>letter-spacing</c> or <c>word-spacing</c> of an element.
    /// </summary>
    /// <param name="css">The value from the CSS cascade (inline style or stylesheet), or <see langword="null"/>.</param>
    /// <param name="attribute">The presentation attribute's value, or <see langword="null"/>.</param>
    /// <param name="fontState">The element's state after its own font cascade, the basis of <c>em</c> and other units.</param>
    /// <param name="parent">The parent's computed value, inherited when no source is valid.</param>
    /// <returns>The element's computed spacing (see <see cref="TextSpacing"/>).</returns>
    /// <remarks>
    ///     The first valid source wins, CSS before the attribute; an invalid value is ignored, so the next source or the
    ///     inherited value applies, as in Edge. <c>inherit</c>, <c>unset</c> and <c>revert</c> take the parent's value,
    ///     <c>initial</c> and <c>normal</c> are zero, a plain percentage is kept relative to the font size of each
    ///     character, and any other length (a unitless number too, as browsers accept it) is resolved here. Negative
    ///     values are valid.
    /// </remarks>
    internal static TextSpacing ResolveTextSpacing(string? css, string? attribute, RenderState fontState, TextSpacing parent)
    {
        foreach (var raw in (ReadOnlySpan<string?>)[css, attribute])
        {
            if (TryParseTextSpacing(raw, fontState, parent, out var spacing))
            {
                return spacing;
            }
        }

        return parent;
    }

    /// <summary>
    ///     Parses one source's <c>letter-spacing</c> or <c>word-spacing</c> value (see <see cref="ResolveTextSpacing"/>).
    /// </summary>
    /// <param name="raw">The raw value, or <see langword="null"/> when the source does not set it.</param>
    /// <param name="fontState">The element's state after its own font cascade.</param>
    /// <param name="parent">The parent's computed value, for the CSS-wide keywords that inherit.</param>
    /// <param name="spacing">The computed value when this method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the value is valid.</returns>
    private static bool TryParseTextSpacing(string? raw, RenderState fontState, TextSpacing parent, out TextSpacing spacing)
    {
        spacing = default;
        var text = raw?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return false;
        }

        switch (ParseCssWideKeyword(text))
        {
            case CssWideKeyword.Inherit:
                spacing = parent;
                return true;
            case CssWideKeyword.Initial:
                return true;
        }

        if (text.Equals("normal", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        // A plain percentage stays relative: resolved against a font size of 1 it is the fraction itself
        if (text.EndsWith('%') && !text.Contains('('))
        {
            if (!TryResolveLength(text, fontState with { FontSize = 1f }, PercentageAxis.FontSize, out var fraction, out _))
            {
                return false;
            }

            spacing = new TextSpacing(0f, fraction);
            return true;
        }

        if (!TryResolveLength(text, fontState, PercentageAxis.FontSize, out var length, out _))
        {
            return false;
        }

        spacing = new TextSpacing(length, 0f);
        return true;
    }
}
