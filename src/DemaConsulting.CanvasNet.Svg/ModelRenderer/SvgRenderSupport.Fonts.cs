using DemaConsulting.CanvasNet.Fonts;
using DemaConsulting.Fonts;

namespace DemaConsulting.CanvasNet.Svg.ModelRenderer;

internal static partial class SvgRenderSupport
{
    // ================================================================================================
    // Default font resolution (no caller-registered font satisfies the font-family)
    // ================================================================================================

    /// <summary>
    ///     The numeric <c>font-weight</c> at or above which the default font resolution treats the
    ///     requested weight as "bold" - the conventional CSS threshold for choosing the bold member of
    ///     a two-weight (regular/bold) family.
    /// </summary>
    private const int BoldWeightThreshold = 600;

    /// <summary>
    ///     Resolves the font of a run from plain values, the core used by the model renderer.
    /// </summary>
    /// <param name="fonts">The caller-registered font faces, or <see langword="null"/>.</param>
    /// <param name="defaultFonts">The default font resolver of the render.</param>
    /// <param name="fontFamily">The <c>font-family</c> list text, or <see langword="null"/>.</param>
    /// <param name="requestedWeight">The computed font weight.</param>
    /// <param name="requestedStyle">The computed font style.</param>
    /// <returns>The font; never <see langword="null"/>.</returns>
    internal static TrueTypeFont ResolveFontCore(
        IReadOnlyDictionary<string, IReadOnlyList<SvgFontFace>>? fonts,
        FontResolver defaultFonts,
        string? fontFamily,
        int requestedWeight,
        SvgFontStyle requestedStyle)
    {
        if (fonts != null)
        {
            var registered = MatchFont(fontFamily, requestedWeight, requestedStyle, fonts);
            if (registered != null)
            {
                return registered;
            }
        }

        var bold = requestedWeight >= BoldWeightThreshold;
        var italic = requestedStyle == SvgFontStyle.Italic;
        return FontChain.LoadResolved(defaultFonts.Resolve(fontFamily, bold, italic, out _));
    }
}
