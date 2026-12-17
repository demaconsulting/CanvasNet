using DemaConsulting.CanvasNet.Fonts;
using static DemaConsulting.CanvasNet.Svg.SvgCodec;

namespace DemaConsulting.CanvasNet.Svg.ModelRenderer;

/// <summary>
///     The fonts of one render: the faces a caller registered and the default resolution (installed fonts, the generic
///     families, and the bundled Liberation fonts) that the element renderer applies when no registered face fits.
/// </summary>
/// <remarks>
///     It holds the same facts as the font part of the element renderer's render context and resolves with the same
///     shared helper, so both renderers pick the same font for the same family, weight, and style. The default resolver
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
            _defaults ??= new FontResolver(new FontResolverOptions { UseSystemFonts = useSystemFonts }),
            fontFamily,
            weight,
            style);
}
