using System.Numerics;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Drawing;
using DemaConsulting.CanvasNet.Fonts;
using DemaConsulting.CanvasNet.Geometry;
using DemaConsulting.Fonts;
using Path = DemaConsulting.CanvasNet.Geometry.Path;

namespace DemaConsulting.CanvasNet.Vsdx;

/// <summary>
///     Implements the <see cref="VsdxDocument"/> text-painting primitive: paints a resolved
///     <see cref="VsdxTextLayout"/>'s glyph ink onto a <see cref="Surface"/>, and the
///     system/standard-chain font-resolution helper <see cref="ResolveTextFont"/> this milestone's
///     <c>fontResolver</c> delegate is driven with. A direct structural trim of
///     <c>PptxDocument.TextRender.cs</c>'s own glyph-painting pattern. No run-level outline stroke exists in the resolved <see cref="VsdxTextLayout"/>
///     model, so none is painted (out of scope - see the originating plan report's Scope
///     section); underline, strikethrough and overline <c>DecorationBars</c> are painted before
///     the glyphs. Wired into the shipped public rendering pipeline since
///     Milestone 7: <c>VsdxDocument.Render.cs</c>'s <c>RenderShapeRecursive</c> calls
///     <see cref="PaintTextLayout"/> for every resolved shape whose effective <c>HideText</c>
///     cell does not suppress it.
/// </summary>
public sealed partial class VsdxDocument
{
    /// <summary>
    ///     Paints every glyph in <paramref name="layout"/> onto <paramref name="surface"/>,
    ///     composing each glyph's own <c>1/UnitsPerEm</c> outline scale, its resolved size, its
    ///     shape-local baseline origin, and <paramref name="shapeToSurfaceTransform"/> into a
    ///     single glyph-to-surface matrix. A glyph whose outline has no subpaths (a space or
    ///     control character - though <see cref="ResolveTextLayout"/> already omits whitespace
    ///     glyphs from <see cref="VsdxTextLayout.Glyphs"/>, a defensive, resolver-agnostic check)
    ///     is skipped entirely rather than painting an empty fill.
    /// </summary>
    /// <param name="surface">The surface to paint onto.</param>
    /// <param name="layout">The resolved text layout to paint.</param>
    /// <param name="shapeToSurfaceTransform">The transform mapping the owning shape's own local coordinate space into surface pixel space.</param>
    internal static void PaintTextLayout(Surface surface, VsdxTextLayout layout, Matrix3x2 shapeToSurfaceTransform)
    {
        foreach (var bar in layout.DecorationBars)
        {
            var half = (float)(bar.ThicknessInches / 2d);
            var cy = (float)bar.CenterYInches;
            var barBuilder = new PathBuilder();
            barBuilder.MoveTo(new Vector2((float)bar.X0Inches, cy - half));
            barBuilder.LineTo(new Vector2((float)bar.X1Inches, cy - half));
            barBuilder.LineTo(new Vector2((float)bar.X1Inches, cy + half));
            barBuilder.LineTo(new Vector2((float)bar.X0Inches, cy + half));
            barBuilder.Close();
            PathFiller.Fill(surface, barBuilder.Build().Transform(shapeToSurfaceTransform), bar.Color, FillRule.NonZero);
        }

        foreach (var glyph in layout.Glyphs)
        {
            var outline = glyph.Font.GetGlyphOutline(glyph.GlyphIndex);
            if (outline.Subpaths.Count == 0)
            {
                continue;
            }

            // TrueType glyph outlines use a y-up font coordinate system (positive y points toward
            // the ascender), matching this unit's own shape-local space convention (see
            // VsdxShapeTransform's own remarks) - unlike Pptx's y-down DrawingML space, no sign
            // flip on the glyph scale's Y component is needed here: outline coordinates above the
            // baseline (positive font-space y) must map to ink above OriginYInches (also positive-
            // up, shape-local y), which a positive Y scale already achieves directly.
            var glyphScale = (float)(glyph.SizeInches / glyph.Font.UnitsPerEm);

            var localGlyphMatrix =
                Matrix3x2.CreateScale(glyphScale, glyphScale) *
                Matrix3x2.CreateTranslation((float)glyph.OriginXInches, (float)glyph.OriginYInches);

            var builder = new PathBuilder();
            builder.AppendPath(outline, localGlyphMatrix);
            var localPath = builder.Build();

            PathFiller.Fill(surface, localPath.Transform(shapeToSurfaceTransform), glyph.Color, FillRule.NonZero);
        }
    }

    /// <summary>Preferred glyph-fallback families, searched in order before any other installed font.</summary>
    private static readonly string[] FallbackFamilies =
    [
        "Segoe UI Symbol", "Segoe UI Emoji", "Arial Unicode MS", "Cambria Math", "DejaVu Sans", "Noto Sans Symbols",
        "Noto Sans Symbols2", "Noto Sans", "Symbola", "Apple Symbols", "Segoe UI", "Arial", "Liberation Sans",
    ];

    /// <summary>
    ///     The most per-(code point, bold, italic) results <see cref="FallbackResults"/> retains. The cache is a pure
    ///     memoization, so exceeding the limit (untrusted text can name any number of code points) only means later
    ///     code points are looked up on every call instead of once.
    /// </summary>
    private const int MaxCachedFallbackResults = 4096;

    /// <summary>Per-(code point, bold, italic) fallback results (null = nothing covers it), shared by all documents; bounded by <see cref="MaxCachedFallbackResults"/>. A <see cref="System.Collections.Concurrent.ConcurrentDictionary{TKey, TValue}"/> rejects a null key only; a null value (a negative result) is stored as it is.</summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(int CodePoint, bool Bold, bool Italic), TrueTypeFont?> FallbackResults = new();

    /// <summary>
    ///     Tells whether the result for a code point and style is cached (a test seam: a negative result is cached too).
    /// </summary>
    /// <param name="codePoint">The code point.</param>
    /// <param name="bold">Whether bold is requested.</param>
    /// <param name="italic">Whether italic is requested.</param>
    /// <returns><see langword="true"/> when the result is in the cache.</returns>
    internal static bool IsFallbackResultCached(int codePoint, bool bold, bool italic) =>
        FallbackResults.ContainsKey((codePoint, bold, italic));

    /// <summary>
    ///     Default per-glyph fallback: finds an installed font (preferred symbol/Unicode families
    ///     first, then every other installed face, then the Liberation faces, then the rest of the standard chain of
    ///     DemaConsulting.Fonts) that has a
    ///     glyph for <paramref name="codePoint"/>, preferring the requested bold/italic style.
    ///     Results are cached (bounded); <see langword="null"/> means no font covers the code point.
    /// </summary>
    internal static TrueTypeFont? ResolveGlyphFallbackFont(int codePoint, bool bold, bool italic)
    {
        var key = (codePoint, bold, italic);
        if (FallbackResults.TryGetValue(key, out var cached))
        {
            return cached;
        }

        var found = FindGlyphFallbackFont(codePoint, bold, italic);
        if (FallbackResults.Count < MaxCachedFallbackResults)
        {
            FallbackResults.TryAdd(key, found);
        }

        return found;
    }

    /// <summary>
    ///     Loads an installed face transiently: unlike <see cref="FontChain.Load(FontFace)"/> nothing is
    ///     retained, so the sweep of every installed face cannot pin every font it examines in memory (or push the
    ///     faces of the standard chain out of the bounded face cache).
    /// </summary>
    private static TrueTypeFont? LoadFallbackFontTransient(FontFace face)
    {
        try
        {
            using var stream = face.Open();
            return TrueTypeFont.Load(stream, face.FaceIndex);
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException
            or ArgumentException or NotSupportedException or OverflowException or System.Security.SecurityException)
        {
            // A vanished, unreadable or damaged file is not a failure
            return null;
        }
    }

    // Preferred families are few, so their fonts stay cached (the bounded face cache); the sweep of every other
    // installed face loads each face transiently so an uncovered code point cannot pin every font in memory.
    private static TrueTypeFont? LoadFallbackFont(FontFace face, bool cache)
    {
        if (!cache)
        {
            return LoadFallbackFontTransient(face);
        }

        try
        {
            return FontChain.Load(face);
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException
            or ArgumentException or NotSupportedException or OverflowException or System.Security.SecurityException)
        {
            return null;
        }
    }

    private static IEnumerable<(FontFace Face, bool Cache)> EnumerateFallbackCandidates(bool bold, bool italic)
    {
        var faces = SystemFontCatalog.Faces;
        foreach (var family in FallbackFamilies)
        {
            foreach (var face in faces.Where(f => string.Equals(f.Family, family, StringComparison.OrdinalIgnoreCase))
                         .OrderBy(f => (f.IsBold == bold ? 0 : 1) + (f.IsItalic == italic ? 0 : 1)))
            {
                yield return (face, true);
            }
        }

        foreach (var face in faces.OrderBy(f => (f.IsBold == bold ? 0 : 1) + (f.IsItalic == italic ? 0 : 1)))
        {
            yield return (face, false);
        }
    }

    private static TrueTypeFont? FindGlyphFallbackFont(int codePoint, bool bold, bool italic)
    {
        foreach (var (face, cache) in EnumerateFallbackCandidates(bold, italic))
        {
            if (LoadFallbackFont(face, cache) is { } font && font.GetGlyphIndex(codePoint) != 0)
            {
                // A sweep hit is promoted into the shared face cache (the face is loaded again, retained) so all
                // results for the same file/face share one font rather than each holding a private copy.
                return cache ? font : LoadFallbackFont(face, cache: true) ?? font;
            }
        }

        var standard = FontChain.LoadDefault(serif: false, fixedPitch: false, bold, italic);
        if (standard.GetGlyphIndex(codePoint) != 0)
        {
            return standard;
        }

        // Last step: the rest of the standard chain (math operators, arrows, symbols); null only when it misses too.
        var (chainFont, chainGlyph) = FontChain.Resolve(standard, codePoint);
        return chainGlyph != 0 ? chainFont : null;
    }

    /// <summary>
    ///     Resolves a VisioML <c>Font</c> cell's family-name hint to a run's <see cref="TrueTypeFont"/>:
    ///     searches the host operating system's installed fonts via <c>DemaConsulting.Fonts</c>'
    ///     <c>SystemFontCatalog.FindBestMatch</c> (through <see cref="FontChain.TryLoadInstalled(string?, bool, bool, bool, bool)"/>; VisioML never signals
    ///     serif/fixed-pitch classification, so both are always passed as <see langword="false"/>, mirroring
    ///     <c>PptxDocument.ResolveTextFont</c>'s own convention), falling back to a
    ///     Liberation Sans face (<see cref="FontChain.LoadDefault(bool, bool, bool, bool)"/>) when no
    ///     installed font matches. This is the default <c>fontResolver</c> delegate production
    ///     callers drive <see cref="ResolveTextLayout"/> with; a test may inject its own delegate
    ///     instead for deterministic, machine-independent assertions.
    /// </summary>
    /// <param name="familyNameHint">The resolved <c>Font</c> cell's family name hint.</param>
    /// <param name="bold">Whether a bold variant is preferred.</param>
    /// <param name="italic">Whether an italic variant is preferred.</param>
    /// <returns>The resolved <see cref="TrueTypeFont"/>.</returns>
    internal static TrueTypeFont ResolveTextFont(string familyNameHint, bool bold, bool italic) =>
        FontChain.LoadInstalledOrDefault(familyNameHint, bold, italic, serif: false, fixedPitch: false);
}
