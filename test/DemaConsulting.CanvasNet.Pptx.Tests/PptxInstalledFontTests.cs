using DemaConsulting.CanvasNet.Fonts;
using DemaConsulting.Fonts;

namespace DemaConsulting.CanvasNet.Pptx.Tests;

/// <summary>
///     Test for the installed-font path of <c>PptxDocument.TextRender.cs</c>: the match of a <c>&lt;a:latin&gt;</c> family
///     name hint against the installed fonts (as in 0.3.0). Unconditional on every runner; the assertion is strengthened
///     when a well-known family is installed.
/// </summary>
public class PptxInstalledFontTests
{
    /// <summary>
    ///     The default text font is the installed face that matches the family when a well-known family is installed, and a
    ///     usable font otherwise.
    /// </summary>
    [Fact]
    public void PptxDocument_ResolveTextFont_InstalledFamily_UsesTheInstalledFace()
    {
        var family = new[] { "Arial", "Helvetica", "Liberation Sans", "DejaVu Sans", "Nimbus Sans", "Segoe UI" }.FirstOrDefault(
            name => SystemFontCatalog.Faces.Any(f => string.Equals(f.Family, name, StringComparison.OrdinalIgnoreCase)));

        var font = PptxDocument.ResolveTextFont(family ?? "TotallyUnlikelyFontFamilyXyzzy", false, false);

        Assert.NotEqual(0, font.GetGlyphIndex('A'));
        if (family is not null)
        {
            Assert.True(FontFaceCache.Shared.TryGetFace(font, out var face));
            Assert.Equal(family, face.Family, ignoreCase: true);
        }
    }
}
