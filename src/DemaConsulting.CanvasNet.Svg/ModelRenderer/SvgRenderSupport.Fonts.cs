using DemaConsulting.CanvasNet.Fonts;
using DemaConsulting.Fonts;

namespace DemaConsulting.CanvasNet.Svg.ModelRenderer;

internal static partial class SvgRenderSupport
{
    // ================================================================================================
    // Default font resolution (no caller-registered font satisfies the font-family)
    // ================================================================================================

    /// <summary>The lowest CSS <c>font-weight</c> number (CSS Fonts 4).</summary>
    private const int MinimumFontWeight = 1;

    /// <summary>The highest CSS <c>font-weight</c> number (CSS Fonts 4).</summary>
    private const int MaximumFontWeight = 1000;

    /// <summary>
    ///     Resolves the font of a run from plain values, the core used by the model renderer.
    /// </summary>
    /// <param name="fonts">The caller-registered font faces, or <see langword="null"/>.</param>
    /// <param name="defaultFonts">The default font resolver of the render.</param>
    /// <param name="fontFamily">The <c>font-family</c> list text, or <see langword="null"/>.</param>
    /// <param name="requestedWeight">The computed font weight.</param>
    /// <param name="requestedStyle">The computed font style.</param>
    /// <returns>The font; never <see langword="null"/>.</returns>
    /// <remarks>
    ///     A face that the caller registered for the family is chosen by this library's own closest-face policy
    ///     (<see cref="MatchFont"/>). Otherwise the default resolver chooses the face by the weight itself, taking the
    ///     face of the nearest weight by the CSS Fonts Level 4 rule when the family has none of that weight (a family such as
    ///     Montserrat has Light, Regular, Bold, and ExtraBold faces; Liberation has Regular and Bold). A weight outside
    ///     1 to 1000 (a model built in code can state one) is brought into that range first.
    /// </remarks>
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

        var weight = Math.Clamp(requestedWeight, MinimumFontWeight, MaximumFontWeight);
        var italic = requestedStyle == SvgFontStyle.Italic;
        return FontChain.LoadResolved(defaultFonts.Resolve(fontFamily, weight, italic, out _));
    }
}
