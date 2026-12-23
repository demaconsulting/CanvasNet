using DemaConsulting.CanvasNet.Fonts;

namespace DemaConsulting.CanvasNet.Pdf;

public sealed partial class PdfDocument
{
    /// <summary>
    ///     The substitute fonts of a font that embeds no font program: the closest system font or the font of the standard chain
    ///     (DemaConsulting.Fonts)
    ///     (see <c>PdfDocument.FontFallback.cs</c>), looked up by the Unicode value PdfKit resolves for each
    ///     character code.
    /// </summary>
    private sealed class SubstituteFont
    {
        /// <summary>
        ///     Gets the ordered, non-empty list of candidate loaded fonts: the primary match and the plain
        ///     Liberation Sans for an ordinary non-embedded font, or the bundled Noto
        ///     <c>Symbol</c>/<c>ZapfDingbats</c> union (see <c>PdfDocument.FontFallback.cs</c>'s
        ///     <c>ResolveSymbolicNotoFallback</c>) in a fixed glyph-lookup priority order.
        /// </summary>
        internal required IReadOnlyList<TrueTypeFont> Fonts { get; init; }

        /// <summary>
        ///     Gets a value indicating whether a code point that none of <see cref="Fonts"/> covers is then
        ///     looked up in the standard chain (<see cref="FontChain.Resolve(TrueTypeFont, int)"/>). Set only for an ordinary
        ///     non-embedded font (the <c>Symbol</c>/<c>ZapfDingbats</c> lists already carry the Noto fonts).
        ///     The chain is consulted lazily, on a miss only, so a page whose text every listed font covers
        ///     never loads it.
        /// </summary>
        internal bool UseGlyphFallbackChain { get; init; }

        /// <summary>
        ///     Resolves a Unicode code point to a font and glyph index: the first candidate whose
        ///     <see cref="TrueTypeFont.GetGlyphIndex"/> returns a non-zero glyph index wins; when none covers
        ///     the code point and it is expected to draw (<see cref="DemaConsulting.Fonts.GlyphFallback.NeedsGlyph"/>), the
        ///     standard chain is consulted; a total miss yields the first font's <c>.notdef</c> (glyph <c>0</c>).
        /// </summary>
        /// <param name="codepoint">The Unicode code point (<c>0</c> when the character code has no Unicode value).</param>
        /// <returns>The resolved font and the glyph index within it.</returns>
        internal (TrueTypeFont Font, int GlyphIndex) Resolve(int codepoint)
        {
            var winningFont = Fonts[0];
            var glyphIndex = 0;
            foreach (var candidate in Fonts)
            {
                var candidateGlyphIndex = candidate.GetGlyphIndex(codepoint);
                if (candidateGlyphIndex != 0)
                {
                    winningFont = candidate;
                    glyphIndex = candidateGlyphIndex;
                    break;
                }
            }

            // Lazy chain: only a code point every listed font missed (and that is expected to draw) touches
            // the standard chain. Fonts[^1] is the plain Liberation Sans, already a miss, so this
            // yields the first chain font that covers it; a total miss keeps the first font's .notdef.
            if (glyphIndex == 0 && UseGlyphFallbackChain && DemaConsulting.Fonts.GlyphFallback.NeedsGlyph(codepoint))
            {
                var (chainFont, chainGlyphIndex) = FontChain.Resolve(Fonts[^1], codepoint);
                if (chainGlyphIndex != 0)
                {
                    winningFont = chainFont;
                    glyphIndex = chainGlyphIndex;
                }
            }

            return (winningFont, glyphIndex);
        }
    }

    /// <summary>
    ///     An empty codepoint-to-glyph-name map, used where a bare CFF loader must be given a glyph-name map
    ///     but the font is composite, so glyphs are addressed by the glyph id PdfKit reports.
    /// </summary>
    private static readonly IReadOnlyDictionary<int, string> EmptyCodepointToGlyphName =
        new Dictionary<int, string>();

    /// <summary>
    ///     The actual byte-level container shape of an embedded <c>/FontFile3</c> font program, sniffed from
    ///     the stream's own decoded bytes (see <see cref="SniffFontFile3Shape"/>) rather than trusted from its
    ///     declared <c>/Subtype</c> name - the PDF specification permits, and real-world producers sometimes
    ///     emit, a mismatch between the two.
    /// </summary>
    private enum FontFile3Shape
    {
        /// <summary>
        ///     An SFNT-wrapped font program (TrueType, classic Mac <c>'true'</c>, CFF/OpenType
        ///     <c>'OTTO'</c>, or a <c>'ttcf'</c> collection) - see
        ///     <see cref="Fonts.SfntContainer.LooksLikeSfnt"/>. Loaded via
        ///     <see cref="Fonts.TrueTypeFont.Load(Stream)"/>.
        /// </summary>
        Sfnt,

        /// <summary>
        ///     A bare (standalone, non-SFNT-wrapped) CFF font program - see
        ///     <see cref="Fonts.CffTable.LooksLikeCffHeader"/>. Loaded via
        ///     <see cref="Fonts.TrueTypeFont.LoadType1C"/>.
        /// </summary>
        BareCff,
    }

    /// <summary>
    ///     Sniffs an already-decoded <c>/FontFile3</c> stream's bytes for their actual container shape - an
    ///     SFNT wrapper or a bare CFF header - so the matching <c>Fonts.TrueTypeFont</c> loader is used
    ///     regardless of the stream's declared <c>/Subtype</c> name.
    /// </summary>
    /// <param name="fontBytes">The <c>/FontFile3</c> stream's already-decoded bytes.</param>
    /// <returns>
    ///     The sniffed <see cref="FontFile3Shape"/>, or <see langword="null"/> when <paramref name="fontBytes"/>
    ///     matches neither a recognized SFNT container nor a structurally plausible bare CFF header.
    /// </returns>
    private static FontFile3Shape? SniffFontFile3Shape(byte[] fontBytes)
    {
        if (SfntContainer.LooksLikeSfnt(fontBytes))
        {
            return FontFile3Shape.Sfnt;
        }

        if (CffTable.LooksLikeCffHeader(fontBytes))
        {
            return FontFile3Shape.BareCff;
        }

        return null;
    }
}
