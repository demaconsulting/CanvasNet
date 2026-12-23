using DemaConsulting.CanvasNet.Fonts;
using DemaConsulting.Fonts;

namespace DemaConsulting.CanvasNet.Vsdx.Tests;

/// <summary>
///     Tests for the installed-font paths of <c>VsdxDocument.TextRender.cs</c>: the match of a <c>Font</c> cell against the
///     installed fonts and the glyph fallback that sweeps the installed fonts (as in 0.3.0). Unconditional on every
///     runner; the assertions are strengthened when the machine has the relevant fonts.
/// </summary>
public class VsdxInstalledFontTests
{
    /// <summary>
    ///     A character of the CJK ideographs, which neither the Liberation fonts nor the Noto fonts of the standard chain
    ///     cover, so that only an installed font can supply it.
    /// </summary>
    private const int CjkCodePoint = 0x4E2D;

    /// <summary>
    ///     The default text font is the installed face that matches the family when a well-known family is installed.
    /// </summary>
    [Fact]
    public void VsdxDocument_ResolveTextFont_InstalledFamily_UsesTheInstalledFace()
    {
        var family = new[] { "Arial", "Helvetica", "Liberation Sans", "DejaVu Sans", "Nimbus Sans", "Segoe UI" }.FirstOrDefault(
            name => SystemFontCatalog.Faces.Any(f => string.Equals(f.Family, name, StringComparison.OrdinalIgnoreCase)));

        var font = VsdxDocument.ResolveTextFont(family ?? "TotallyUnlikelyFontFamilyXyzzy", false, false);

        Assert.NotEqual(0, font.GetGlyphIndex('A'));
        if (family is not null)
        {
            Assert.True(FontFaceCache.Shared.TryGetFace(font, out var face));
            Assert.Equal(family, face.Family, ignoreCase: true);
        }
    }

    /// <summary>
    ///     A code point that no font covers (U+10FFFF, a non-character) gives a missing-glyph result (null) without an
    ///     exception, and the negative result is cached, so the second lookup is answered from the cache.
    /// </summary>
    [Fact]
    public void VsdxDocument_ResolveGlyphFallbackFont_CodePointNoFontCovers_ReturnsNullAndCachesTheNegativeResult()
    {
        // The style flags make the key unique to this test (bold and italic together; no other test uses them here)
        Assert.False(VsdxDocument.IsFallbackResultCached(0x10FFFF, true, true));

        var first = Record.Exception(() => VsdxDocument.ResolveGlyphFallbackFont(0x10FFFF, true, true));
        var cachedAfterFirst = VsdxDocument.IsFallbackResultCached(0x10FFFF, true, true);
        var second = VsdxDocument.ResolveGlyphFallbackFont(0x10FFFF, true, true);

        Assert.Null(first);
        Assert.True(cachedAfterFirst);
        Assert.Null(second);
    }

    /// <summary>
    ///     A code point that only an installed font covers is found by the sweep of the installed fonts when such a font
    ///     exists, and is not found (null) when none does.
    /// </summary>
    [Fact]
    public void VsdxDocument_ResolveGlyphFallbackFont_CodePointOnlyInstalledFontsCover_SweepsInstalledFonts()
    {
        var coveredByInstalled = SystemFontCatalog.Faces.Any(f => f.Covers(CjkCodePoint));

        var font = VsdxDocument.ResolveGlyphFallbackFont(CjkCodePoint, false, false);

        if (coveredByInstalled)
        {
            Assert.NotNull(font);
            Assert.NotEqual(0, font.GetGlyphIndex(CjkCodePoint));
        }
        else
        {
            Assert.Null(font);
        }
    }
}
