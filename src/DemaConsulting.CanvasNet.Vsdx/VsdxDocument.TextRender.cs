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

    /// <summary>Preferred glyph-fallback families, searched in order (installed fonts and the standard chain) before the default chain order.</summary>
    private static readonly string[] FallbackFamilies =
    [
        "Segoe UI Symbol", "Segoe UI Emoji", "Arial Unicode MS", "Cambria Math", "DejaVu Sans", "Noto Sans Symbols",
        "Noto Sans Symbols2", "Noto Sans", "Symbola", "Apple Symbols", "Segoe UI", "Arial", "Liberation Sans",
    ];

    /// <summary>
    ///     The resolver of the fonts of the diagram: the operating system's installed fonts are always consulted,
    ///     then the standard chain (<see cref="FontChain.Standard"/>). Its request cache is bounded.
    /// </summary>
    private static readonly FontResolver SystemFontResolver =
        FontChain.CreateResolver(new FontResolverOptions { UseSystemFonts = true });

    /// <summary>
    ///     Default per-glyph fallback: finds a font (preferred symbol/Unicode families
    ///     first when installed, then the Liberation face of the requested style, then the rest of the standard chain of
    ///     DemaConsulting.Fonts) that has a
    ///     glyph for <paramref name="codePoint"/>, preferring the requested bold/italic style.
    ///     <see langword="null"/> means no font covers the code point. Nothing is cached here: the parsed fonts
    ///     come from the bounded shared face cache and the resolver keeps a bounded request cache, so untrusted
    ///     text cannot grow memory without limit.
    /// </summary>
    internal static TrueTypeFont? ResolveGlyphFallbackFont(int codePoint, bool bold, bool italic)
    {
        foreach (var family in FallbackFamilies)
        {
            var resolved = SystemFontResolver.Resolve($"\"{family}\"", bold, italic, out var failure);
            if (failure is not null)
            {
                continue;
            }

            var font = FontChain.LoadResolved(resolved);
            if (font.GetGlyphIndex(codePoint) != 0)
            {
                return font;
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
    ///     searches the host operating system's installed fonts and then the standard chain of DemaConsulting.Fonts
    ///     through a <see cref="FontResolver"/> (VisioML never signals serif/fixed-pitch
    ///     classification, so the design is always sans-serif, mirroring
    ///     <c>PptxDocument.ResolveTextFont</c>'s own convention), falling back to a
    ///     Liberation Sans face (<see cref="FontChain.LoadDefault"/>) when no
    ///     installed font matches. This is the default <c>fontResolver</c> delegate production
    ///     callers drive <see cref="ResolveTextLayout"/> with; a test may inject its own delegate
    ///     instead for deterministic, machine-independent assertions.
    /// </summary>
    /// <param name="familyNameHint">The resolved <c>Font</c> cell's family name hint.</param>
    /// <param name="bold">Whether a bold variant is preferred.</param>
    /// <param name="italic">Whether an italic variant is preferred.</param>
    /// <returns>The resolved <see cref="TrueTypeFont"/>.</returns>
    internal static TrueTypeFont ResolveTextFont(string familyNameHint, bool bold, bool italic)
    {
        // The hint as a quoted name, then the sans-serif keyword: a family that is not installed gives Liberation Sans
        var quoted = familyNameHint.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal);
        var resolved = SystemFontResolver.Resolve($"\"{quoted}\", sans-serif", bold, italic, out _);
        return FontChain.LoadResolved(resolved);
    }
}
