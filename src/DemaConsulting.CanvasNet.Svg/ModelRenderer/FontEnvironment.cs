using DemaConsulting.CanvasNet.Fonts;
using DemaConsulting.Fonts;
using static DemaConsulting.CanvasNet.Svg.ModelRenderer.SvgRenderSupport;

namespace DemaConsulting.CanvasNet.Svg.ModelRenderer;

/// <summary>
///     The fonts of one render: the faces a caller registered and the default resolution (installed fonts, the generic
///     families, and the standard DemaConsulting.Fonts chain of <c>FontChain</c>) that applies when no registered face
///     fits.
/// </summary>
/// <remarks>
///     It resolves through the shared <c>SvgRenderSupport</c> helper. The default resolver
///     is created on first use and caches per render. The class is not thread-safe; one render uses one environment.
/// </remarks>
/// <param name="registered">The caller-registered font faces by family, or <see langword="null"/>.</param>
/// <param name="useSystemFonts">Whether installed fonts take part in the default resolution.</param>
internal sealed class FontEnvironment(IReadOnlyDictionary<string, IReadOnlyList<SvgFontFace>>? registered, bool useSystemFonts)
{
    /// <summary>The default resolver, created on first use.</summary>
    private FontResolver? _defaults;

    /// <summary>Resolves the font for a family list, a weight, and a style.</summary>
    /// <param name="fontFamily">The <c>font-family</c> list text, or <see langword="null"/> for none.</param>
    /// <param name="weight">The computed font weight.</param>
    /// <param name="style">The computed font style.</param>
    /// <returns>The font; never <see langword="null"/>.</returns>
    public TrueTypeFont Resolve(string? fontFamily, int weight, SvgFontStyle style) =>
        ResolveFontCore(
            registered,
            _defaults ??= FontChain.CreateResolver(new FontResolverOptions { UseSystemFonts = useSystemFonts }),
            fontFamily,
            weight,
            style);
}
