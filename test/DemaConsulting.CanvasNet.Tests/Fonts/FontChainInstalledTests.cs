using DemaConsulting.CanvasNet.Fonts;
using DemaConsulting.Fonts;
using DemaConsulting.Fonts.Liberation;

namespace DemaConsulting.CanvasNet.Tests.Fonts;

/// <summary>
///     Tests for the installed-font path of <see cref="FontChain"/> (<see cref="FontChain.TryLoadInstalled(string?, bool, bool, bool, bool)"/> and
///     <see cref="FontChain.LoadInstalledOrDefault(string?, bool, bool, bool, bool)"/> and their weight overloads), which keeps the 0.3.0 matching of a family-name hint against the
///     operating system's installed fonts for the Pdf, Pptx, and Vsdx text paths. They run unconditionally on every runner
///     and strengthen their assertions when a well-known family is installed, so each asserts something that is true
///     however many (or few) fonts the machine has.
/// </summary>
public class FontChainInstalledTests
{
    /// <summary>
    ///     The well-known sans-serif families that <c>SystemFontCatalog.FindBestMatch</c> itself looks for.
    /// </summary>
    private static readonly string[] PlatformSansFamilies = ["Arial", "Helvetica", "Liberation Sans", "DejaVu Sans", "Nimbus Sans", "Segoe UI"];

    /// <summary>
    ///     A made-up family name that no machine has installed.
    /// </summary>
    private const string MadeUpFamily = "TotallyUnlikelyFontFamilyXyzzy";

    /// <summary>
    ///     Gets the first platform-typical family that is installed, or <see langword="null"/>.
    /// </summary>
    internal static string? InstalledPlatformFamily() =>
        PlatformSansFamilies.FirstOrDefault(
            family => SystemFontCatalog.Faces.Any(f => string.Equals(f.Family, family, StringComparison.OrdinalIgnoreCase)));

    /// <summary>
    ///     When a platform-typical family is installed, its parsed font is returned for its own family name and comes from the
    ///     face that the installed-font catalog matched; when none is installed, a made-up family has no match.
    /// </summary>
    [Fact]
    public void FontChain_TryLoadInstalled_InstalledFamily_LoadsTheMatchedInstalledFace()
    {
        var family = InstalledPlatformFamily();

        if (family is null)
        {
            // The generic tier of the match searches exactly these families, so nothing can match a made-up name
            Assert.Null(FontChain.TryLoadInstalled(MadeUpFamily, false, false, serif: false, fixedPitch: false));
            return;
        }

        var font = FontChain.TryLoadInstalled(family, false, false, serif: false, fixedPitch: false);

        Assert.NotNull(font);
        Assert.True(FontFaceCache.Shared.TryGetFace(font, out var face));
        Assert.Equal(family, face.Family, ignoreCase: true);
        Assert.NotEqual(0, font.GetGlyphIndex('A'));
        Assert.Same(font, FontChain.Load(SystemFontCatalog.FindBestMatch(family, false, false, false, false)!));
    }

    /// <summary>
    ///     A family that is not installed always gives a usable font: the best generic installed match when the machine has
    ///     one, else the default Liberation face of the design and style.
    /// </summary>
    [Fact]
    public void FontChain_LoadInstalledOrDefault_MadeUpFamily_GivesUsableFont()
    {
        var font = FontChain.LoadInstalledOrDefault(MadeUpFamily, true, false, serif: false, fixedPitch: false);

        Assert.NotEqual(0, font.GetGlyphIndex('A'));
    }

    /// <summary>
    ///     With no installed match the default face of the requested design and style is used, so an unknown family never
    ///     fails; the default is the Liberation face the standard chain gives.
    /// </summary>
    [Fact]
    public void FontChain_LoadInstalledOrDefault_NoInstalledMatch_IsTheStandardDefaultFace()
    {
        if (FontChain.TryLoadInstalled(MadeUpFamily, false, false, serif: true, fixedPitch: false) is not null)
        {
            // An installed generic serif family was matched on this machine, which is the documented tier 2 of the match
            return;
        }

        var font = FontChain.LoadInstalledOrDefault(MadeUpFamily, false, false, serif: true, fixedPitch: false);

        Assert.Same(FontChain.LoadDefault(serif: true, fixedPitch: false, bold: false, italic: false), font);
    }

    /// <summary>
    ///     A member of an installed collection (a face with a non-zero face index) loads through the face index, and the
    ///     cache keeps it apart from the face 0 of the same file.
    /// </summary>
    [Fact]
    public void FontChain_Load_InstalledCollectionMember_LoadsThroughFaceIndex()
    {
        var member = SystemFontCatalog.Faces.FirstOrDefault(f => f.FaceIndex > 0);

        if (member is null)
        {
            // No collection installed here: the plain installed face still loads through the same path
            var first = SystemFontCatalog.Faces.FirstOrDefault();
            if (first is not null)
            {
                Assert.True(FontChain.Load(first).GlyphCount > 0);
            }

            return;
        }

        var font = FontChain.Load(member);

        Assert.True(font.GlyphCount > 0);
        Assert.Same(font, FontChain.Load(member));
    }

    /// <summary>
    ///     The weight overload of the installed-font match gives the same font as the bold flag for the weights that the
    ///     flag stands for (400 regular, 700 bold) and finds nothing for a made-up family, however many fonts the machine has.
    /// </summary>
    [Fact]
    public void FontChain_TryLoadInstalled_WeightOverload_AgreesWithBoldFlagAtRegularAndBold()
    {
        var family = InstalledPlatformFamily();

        if (family is null)
        {
            // The generic tier of the match searches exactly the platform families, so nothing matches a made-up name
            Assert.Null(FontChain.TryLoadInstalled(MadeUpFamily, 300, false, serif: false, fixedPitch: false));
            return;
        }

        Assert.Same(
            FontChain.TryLoadInstalled(family, false, false, serif: false, fixedPitch: false),
            FontChain.TryLoadInstalled(family, 400, false, serif: false, fixedPitch: false));
        Assert.Same(
            FontChain.TryLoadInstalled(family, true, false, serif: false, fixedPitch: false),
            FontChain.TryLoadInstalled(family, 700, false, serif: false, fixedPitch: false));
    }

    /// <summary>
    ///     With no installed match the weight overload falls back to the default face of the nearest weight of the standard
    ///     chain (Liberation: 800 gives bold, 300 gives regular), so an unknown family never fails.
    /// </summary>
    [Fact]
    public void FontChain_LoadInstalledOrDefault_WeightOverload_NoInstalledMatch_IsTheDefaultFaceOfTheNearestWeight()
    {
        if (FontChain.TryLoadInstalled(MadeUpFamily, 800, false, serif: false, fixedPitch: false) is not null)
        {
            // An installed generic sans family was matched on this machine, which is the documented tier 2 of the match
            return;
        }

        var heavy = FontChain.LoadInstalledOrDefault(MadeUpFamily, 800, false, serif: false, fixedPitch: false);
        var light = FontChain.LoadInstalledOrDefault(MadeUpFamily, 300, false, serif: false, fixedPitch: false);

        Assert.Same(TrueTypeFont.Load(LiberationFonts.SansBold), heavy);
        Assert.Same(TrueTypeFont.Load(LiberationFonts.SansRegular), light);
    }
}
