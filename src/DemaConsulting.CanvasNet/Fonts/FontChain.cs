using DemaConsulting.Fonts;
using DemaConsulting.Fonts.Liberation;
using DemaConsulting.Fonts.Montserrat;
using DemaConsulting.Fonts.NotoEmoji;
using DemaConsulting.Fonts.NotoMath;
using DemaConsulting.Fonts.NotoSans;
using DemaConsulting.Fonts.NotoSymbols;

namespace DemaConsulting.CanvasNet.Fonts;

/// <summary>
///     The default font fallback chain of CanvasNet and the glyph resolution for text that is drawn with a
///     <see cref="TrueTypeFont"/>: the single place where the library meets DemaConsulting.Fonts, so that no text path
///     loads a font or builds a fallback chain of its own.
/// </summary>
/// <remarks>
///     <para>
///     <see cref="Standard"/> is <see cref="FontFallbackChain.CreateStandard(FontCollection[])"/> of the six font
///     packages that CanvasNet references (Liberation, Noto Sans, Noto Sans Math, Noto Sans Symbols and Symbols 2,
///     Noto Emoji, and Montserrat), in the order of the standard stages with Montserrat last (a family that is not
///     a standard stage follows them, so it never changes which font supplies a glyph that the standard stages
///     cover, and a <c>font-family</c> of <c>Montserrat</c> finds its face in the chain by name). It is machine independent: no installed font is consulted unless a caller turns
///     system fonts on in its font options. <see cref="Load(FontFace)"/> turns a <see cref="FontFace"/> into the parsed font
///     through <see cref="FontFaceCache.Shared"/>, and <see cref="Resolve(TrueTypeFont, int)"/> is the glyph lookup of
///     every text layout: the primary font where it has the glyph, else the first font of the chain's candidates
///     that does.
///     </para>
///     <para>
///     A font that came from <see cref="Load(FontFace)"/> keeps its face, so its candidates are the ones that
///     <see cref="FontFallbackChain.GetCandidates(FontFace)"/> gives for that face (the design, serif or not, and the
///     style are the face's). A font that a caller parsed itself (a user-supplied font or one embedded in a document)
///     has no face; its candidates are those of <see cref="FontFallbackChain.GetCandidates(bool, bool, bool, bool)"/>
///     for a sans-serif design with the fixed-pitch, bold, and italic flags of the font itself. Every member is pure or
///     thread-safe.
///     </para>
/// </remarks>
internal static class FontChain
{
    /// <summary>
    ///     Gets the standard fallback chain: Liberation, Noto Sans, Noto Sans Math, Noto Sans Symbols, Noto Sans
    ///     Symbols 2, and Noto Emoji, then Montserrat.
    /// </summary>
    public static FontFallbackChain Standard { get; } = FontFallbackChain.CreateStandard(
        LiberationFonts.Collection,
        NotoSansFonts.Collection,
        NotoMathFonts.Collection,
        NotoSymbolsFonts.Collection,
        NotoEmojiFonts.Collection,
        MontserratFonts.Collection);

    /// <summary>
    ///     Gets the parsed font of a face from the shared cache.
    /// </summary>
    /// <param name="face">The face. Must not be <see langword="null"/>.</param>
    /// <returns>The parsed font, shared by every equal face.</returns>
    public static TrueTypeFont Load(FontFace face) => FontFaceCache.Shared.Load(face);

    /// <summary>
    ///     Creates a <see cref="FontResolver"/> over the standard chain: a CSS <c>font-family</c> list to a face, with the
    ///     Liberation Sans face as the last resort.
    /// </summary>
    /// <param name="options">The resolver options, or <see langword="null"/> for the defaults (the chain only).</param>
    /// <param name="cancellationToken">A token that cancels the scan of the additional directories of the options.</param>
    /// <returns>The resolver.</returns>
    public static FontResolver CreateResolver(FontResolverOptions? options = null, CancellationToken cancellationToken = default) =>
        new(Standard, options, cancellationToken);

    /// <summary>
    ///     Gets the parsed font of a resolved face from the shared cache.
    /// </summary>
    /// <param name="resolved">The result of a <see cref="FontResolver"/> <c>Resolve</c> call. Must not be <see langword="null"/>.</param>
    /// <returns>
    ///     The parsed font. A face whose data this library cannot parse or read (an installed file that is damaged or
    ///     is in a format that CanvasNet does not read) is replaced by the default face of the same weight and style,
    ///     so a text path never fails for an unusable installed font.
    /// </returns>
    public static TrueTypeFont LoadResolved(ResolvedFont resolved)
    {
        ArgumentNullException.ThrowIfNull(resolved);
        try
        {
            return Load(resolved.Face);
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            return LoadDefault(serif: false, fixedPitch: false, resolved.Weight, resolved.Italic);
        }
    }

    /// <summary>
    ///     Gets the parsed font of the installed face that best matches a family-name hint and a style, as the
    ///     0.3.0 <c>SystemFontCatalog.FindBestMatch</c> + <c>Load</c> pair did: an exact family match first, then the
    ///     well-known generic family names (<c>DemaConsulting.Fonts.SystemFontCatalog.FindBestMatch</c>). The
    ///     operating system's fonts are consulted unconditionally; a caller that must not use them does not call this.
    /// </summary>
    /// <param name="familyNameHint">The plain family name, already cleaned of any format-specific decoration.</param>
    /// <param name="bold">Whether a bold style is requested.</param>
    /// <param name="italic">Whether an italic style is requested.</param>
    /// <param name="serif">Whether a serif design is requested (for the generic tier).</param>
    /// <param name="fixedPitch">Whether a fixed-pitch design is requested (for the generic tier).</param>
    /// <returns>
    ///     The parsed font, or <see langword="null"/> when no installed face matches or the matched file cannot be read
    ///     or parsed (a vanished, unreadable, or damaged file is not a failure).
    /// </returns>
    public static TrueTypeFont? TryLoadInstalled(string? familyNameHint, bool bold, bool italic, bool serif, bool fixedPitch) =>
        LoadInstalled(SystemFontCatalog.FindBestMatch(familyNameHint, bold, italic, serif, fixedPitch));

    /// <summary>
    ///     Gets the parsed font of the installed face that best matches a family-name hint, a CSS weight, and a style:
    ///     the weight overload of <see cref="TryLoadInstalled(string?, bool, bool, bool, bool)"/>, which takes the face
    ///     of the nearest weight by the CSS Fonts Level 4 rule instead of a bold flag.
    /// </summary>
    /// <param name="familyNameHint">The plain family name, already cleaned of any format-specific decoration.</param>
    /// <param name="weight">The CSS weight (1 to 1000; 400 is regular and 700 is bold).</param>
    /// <param name="italic">Whether an italic style is requested.</param>
    /// <param name="serif">Whether a serif design is requested (for the generic tier).</param>
    /// <param name="fixedPitch">Whether a fixed-pitch design is requested (for the generic tier).</param>
    /// <returns>As <see cref="TryLoadInstalled(string?, bool, bool, bool, bool)"/>.</returns>
    public static TrueTypeFont? TryLoadInstalled(string? familyNameHint, int weight, bool italic, bool serif, bool fixedPitch) =>
        LoadInstalled(SystemFontCatalog.FindBestMatch(familyNameHint, weight, italic, serif, fixedPitch));

    /// <summary>
    ///     Gets the font for a family-name hint: the best-matching installed font
    ///     (<see cref="TryLoadInstalled(string?, bool, bool, bool, bool)"/>), else the default Liberation face of the design and style.
    /// </summary>
    /// <param name="familyNameHint">The plain family name.</param>
    /// <param name="bold">Whether a bold style is requested.</param>
    /// <param name="italic">Whether an italic style is requested.</param>
    /// <param name="serif">Whether a serif design is requested.</param>
    /// <param name="fixedPitch">Whether a fixed-pitch design is requested.</param>
    /// <returns>The parsed font.</returns>
    public static TrueTypeFont LoadInstalledOrDefault(string? familyNameHint, bool bold, bool italic, bool serif, bool fixedPitch) =>
        TryLoadInstalled(familyNameHint, bold, italic, serif, fixedPitch)
        ?? LoadDefault(serif, fixedPitch, bold, italic);

    /// <summary>
    ///     Gets the font for a family-name hint and a CSS weight: the weight overload of
    ///     <see cref="LoadInstalledOrDefault(string?, bool, bool, bool, bool)"/>.
    /// </summary>
    /// <param name="familyNameHint">The plain family name.</param>
    /// <param name="weight">The CSS weight (1 to 1000; 400 is regular and 700 is bold).</param>
    /// <param name="italic">Whether an italic style is requested.</param>
    /// <param name="serif">Whether a serif design is requested.</param>
    /// <param name="fixedPitch">Whether a fixed-pitch design is requested.</param>
    /// <returns>The parsed font.</returns>
    public static TrueTypeFont LoadInstalledOrDefault(string? familyNameHint, int weight, bool italic, bool serif, bool fixedPitch) =>
        TryLoadInstalled(familyNameHint, weight, italic, serif, fixedPitch)
        ?? LoadDefault(serif, fixedPitch, weight, italic);

    /// <summary>
    ///     Gets the font that is always available when no family was asked for or none was found: the standard
    ///     chain's default face for a design and style (Liberation Sans, Serif, or Mono).
    /// </summary>
    /// <param name="serif">Whether the design is serif.</param>
    /// <param name="fixedPitch">Whether the design is monospaced; it wins over <paramref name="serif"/>.</param>
    /// <param name="bold">Whether the face is bold.</param>
    /// <param name="italic">Whether the face is italic.</param>
    /// <returns>The parsed font.</returns>
    public static TrueTypeFont LoadDefault(bool serif, bool fixedPitch, bool bold, bool italic) =>
        Load(Standard.FindDefault(serif, fixedPitch, bold, italic)
            ?? throw new InvalidOperationException("The standard fallback chain has no default face."));

    /// <summary>
    ///     Gets the font that is always available for a design and a CSS weight: the weight overload of
    ///     <see cref="LoadDefault(bool, bool, bool, bool)"/>, which takes the Liberation face of the nearest weight by the
    ///     CSS Fonts Level 4 rule (Liberation has the weights 400 and 700: 500 and below give regular, 600 and above bold,
    ///     and a weight between them the nearer face in the direction that the rule prefers).
    /// </summary>
    /// <param name="serif">Whether the design is serif.</param>
    /// <param name="fixedPitch">Whether the design is monospaced; it wins over <paramref name="serif"/>.</param>
    /// <param name="weight">The CSS weight (1 to 1000; 400 is regular and 700 is bold).</param>
    /// <param name="italic">Whether the face is italic.</param>
    /// <returns>The parsed font.</returns>
    public static TrueTypeFont LoadDefault(bool serif, bool fixedPitch, int weight, bool italic) =>
        Load(Standard.FindDefault(serif, fixedPitch, weight, italic)
            ?? throw new InvalidOperationException("The standard fallback chain has no default face."));

    /// <summary>
    ///     Loads a face that the installed-font catalog matched, without failing for a file that cannot be used.
    /// </summary>
    /// <param name="face">The matched face, or <see langword="null"/> when nothing matched.</param>
    /// <returns>
    ///     The parsed font, or <see langword="null"/> when there is no face or its file cannot be read or parsed (a
    ///     vanished, unreadable, or damaged file is not a failure).
    /// </returns>
    private static TrueTypeFont? LoadInstalled(FontFace? face)
    {
        if (face is null)
        {
            return null;
        }

        try
        {
            return Load(face);
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException
            or ArgumentException or NotSupportedException or OverflowException or System.Security.SecurityException)
        {
            return null;
        }
    }

    /// <summary>
    ///     Resolves the font and glyph index to draw a code point with, falling back to the standard chain when the
    ///     primary font has no glyph for it.
    /// </summary>
    /// <param name="primary">The font that the caller chose. Must not be <see langword="null"/>.</param>
    /// <param name="codePoint">The Unicode code point.</param>
    /// <returns>
    ///     The primary font and its glyph index when it maps the code point; otherwise, when the code point needs a glyph
    ///     (<see cref="GlyphFallback.NeedsGlyph"/>), the first candidate font of the chain that maps it with that font's
    ///     glyph index; otherwise the primary font with glyph index 0 (its missing-glyph glyph).
    /// </returns>
    public static (TrueTypeFont Font, int GlyphIndex) Resolve(TrueTypeFont primary, int codePoint) =>
        Resolve(primary, codePoint, Standard);

    /// <summary>
    ///     Resolves the font and glyph index to draw a code point with, falling back to a given chain when the primary
    ///     font has no glyph for it.
    /// </summary>
    /// <param name="primary">The font that the caller chose. Must not be <see langword="null"/>.</param>
    /// <param name="codePoint">The Unicode code point.</param>
    /// <param name="chain">The fallback chain. Must not be <see langword="null"/>.</param>
    /// <returns>As <see cref="Resolve(TrueTypeFont, int)"/>.</returns>
    public static (TrueTypeFont Font, int GlyphIndex) Resolve(TrueTypeFont primary, int codePoint, FontFallbackChain chain)
    {
        ArgumentNullException.ThrowIfNull(primary);
        ArgumentNullException.ThrowIfNull(chain);

        // Fast path: nothing is read from the chain for a character the primary font covers or never draws
        var glyph = primary.GetGlyphIndex(codePoint);
        if (glyph != 0 || !GlyphFallback.NeedsGlyph(codePoint))
        {
            return (primary, glyph);
        }

        foreach (var candidate in CandidatesOf(primary, chain))
        {
            // FontFace.Covers reads the character map of the face only (cached per face), so a font that cannot help
            // is never parsed.
            if (!candidate.Covers(codePoint))
            {
                continue;
            }

            var font = Load(candidate);
            if (ReferenceEquals(font, primary))
            {
                continue;
            }

            var candidateGlyph = font.GetGlyphIndex(codePoint);
            if (candidateGlyph != 0)
            {
                return (font, candidateGlyph);
            }
        }

        return (primary, 0);
    }

    /// <summary>
    ///     Lists the characters of a text that neither the primary font nor the standard chain cover.
    /// </summary>
    /// <param name="primary">The font that the caller chose. Must not be <see langword="null"/>.</param>
    /// <param name="text">The text to check. Must not be <see langword="null"/>.</param>
    /// <returns>
    ///     The distinct code points of the text that would be drawn as the missing-glyph box, ascending; empty when
    ///     every visible character resolves. A lone surrogate counts as U+FFFD, as it does when the text is drawn.
    /// </returns>
    public static IReadOnlyList<int> FindMissing(TrueTypeFont primary, string text)
    {
        ArgumentNullException.ThrowIfNull(primary);
        ArgumentNullException.ThrowIfNull(text);

        var missing = new SortedSet<int>();
        foreach (var codePoint in text.EnumerateRunes().Select(rune => rune.Value))
        {
            if (!GlyphFallback.NeedsGlyph(codePoint) || missing.Contains(codePoint))
            {
                continue;
            }

            if (Resolve(primary, codePoint).GlyphIndex == 0)
            {
                missing.Add(codePoint);
            }
        }

        return [.. missing];
    }

    /// <summary>
    ///     Gets the fallback candidates for a primary font.
    /// </summary>
    /// <param name="primary">The primary font.</param>
    /// <param name="chain">The chain.</param>
    /// <returns>
    ///     The candidates of the primary font's own face when the font came from <see cref="Load(FontFace)"/>; otherwise those of a
    ///     sans-serif design with the style flags of the font.
    /// </returns>
    private static IReadOnlyList<FontFace> CandidatesOf(TrueTypeFont primary, FontFallbackChain chain) =>
        FontFaceCache.Shared.TryGetFace(primary, out var face)
            ? chain.GetCandidates(face)
            : chain.GetCandidates(serif: false, primary.IsFixedPitch, primary.IsBold, primary.IsItalic);
}
