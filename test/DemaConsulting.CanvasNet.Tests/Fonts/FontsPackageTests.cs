using DemaConsulting.CanvasNet.Fonts;
using DemaConsulting.CanvasNet.Rendering;
using DemaConsulting.Fonts;
using DemaConsulting.Fonts.Liberation;
using DemaConsulting.Fonts.Montserrat;
using DemaConsulting.Fonts.NotoEmoji;
using DemaConsulting.Fonts.NotoMath;
using DemaConsulting.Fonts.NotoSans;
using DemaConsulting.Fonts.NotoSymbols;

namespace DemaConsulting.CanvasNet.Tests.Fonts;

/// <summary>
///     Downstream tests of the DemaConsulting.Fonts Shared Package: each test proves an advertised feature of the
///     package that CanvasNet relies on (see docs/reqstream/shared/fonts.yaml), through the package's public API and,
///     where practical, through CanvasNet's own use of it (<see cref="TrueTypeFont.Load(FontFace)"/>, the internal
///     <see cref="FontChain"/> and <see cref="TextRenderer"/>).
/// </summary>
public class FontsPackageTests
{
    /// <summary>
    ///     A code point that no font of the standard chain covers (the last private use character of plane 16).
    /// </summary>
    private const int UncoveredCodePoint = 0x10FFFD;

    /// <summary>
    ///     The family names of the standard stages of the chain, in stage order.
    /// </summary>
    private static readonly string[] StandardFamilies =
    [
        "Liberation Sans", "Liberation Serif", "Liberation Mono", "Noto Sans", "Noto Sans Math", "Noto Sans Symbols",
        "Noto Sans Symbols 2", "Noto Emoji",
    ];

    /// <summary>
    ///     The family names of CanvasNet's chain: the standard stages, then Montserrat (a family that is not a standard
    ///     stage follows them).
    /// </summary>
    private static readonly string[] ChainFamilies = [.. StandardFamilies, "Montserrat"];

    /// <summary>
    ///     Gets the six font collections of the Fonts packages.
    /// </summary>
    /// <returns>The collections.</returns>
    private static FontCollection[] Collections() =>
    [
        LiberationFonts.Collection,
        NotoSansFonts.Collection,
        NotoMathFonts.Collection,
        NotoSymbolsFonts.Collection,
        NotoEmojiFonts.Collection,
        MontserratFonts.Collection,
    ];

    /// <summary>
    ///     Gets the Liberation face of a design and style.
    /// </summary>
    /// <param name="serif">Whether the design is serif.</param>
    /// <param name="fixedPitch">Whether the design is monospace (wins over serif).</param>
    /// <param name="bold">Whether the face is bold.</param>
    /// <param name="italic">Whether the face is italic.</param>
    /// <returns>The face.</returns>
    private static FontFace LiberationFace(bool serif, bool fixedPitch, bool bold, bool italic)
    {
        var family = serif ? LiberationFonts.SerifFamily : LiberationFonts.SansFamily;
        if (fixedPitch)
        {
            family = LiberationFonts.MonoFamily;
        }

        return LiberationFonts.Collection.Find(family, bold, italic)
            ?? throw new InvalidOperationException($"No Liberation face {family} bold={bold} italic={italic}");
    }

    /// <summary>
    ///     Creates a resolver over the standard chain of CanvasNet.
    /// </summary>
    /// <param name="options">The resolver options, or <see langword="null"/> for the defaults.</param>
    /// <returns>The resolver.</returns>
    private static FontResolver Resolver(FontResolverOptions? options = null) =>
        FontChain.CreateResolver(options, TestContext.Current.CancellationToken);

    /// <summary>
    ///     Gets the design and style combinations of the default faces.
    /// </summary>
    /// <returns>The 16 combinations of serif, fixed pitch, bold, and italic.</returns>
    public static TheoryData<bool, bool, bool, bool> DesignAndStyleCombinations()
    {
        var data = new TheoryData<bool, bool, bool, bool>();
        foreach (var serif in new[] { false, true })
        {
            foreach (var fixedPitch in new[] { false, true })
            {
                foreach (var bold in new[] { false, true })
                {
                    foreach (var italic in new[] { false, true })
                    {
                        data.Add(serif, fixedPitch, bold, italic);
                    }
                }
            }
        }

        return data;
    }

    /// <summary>
    ///     Proves that a CSS family list resolves to the face of the first family that resolves.
    /// </summary>
    [Fact]
    public void FontsPackage_Resolve_CssFamilyList_FirstResolvableFamilyWins()
    {
        // Arrange: a resolver over the standard chain
        var resolver = Resolver();

        // Act: resolve a list whose first family does not exist and whose second one is a face of the chain
        var resolved = resolver.Resolve("\"No Such Family\", 'Liberation Serif', sans-serif", false, false, out var failure);

        // Assert: the second family wins and loads as the parsed Liberation Serif
        Assert.Equal(LiberationFonts.SerifRegular, resolved.Face);
        Assert.Equal("Liberation Serif", resolved.Family);
        Assert.Equal(FontSource.Bundled, resolved.Source);
        Assert.Null(failure);
        Assert.Same(TrueTypeFont.Load(LiberationFonts.SerifRegular), FontChain.LoadResolved(resolved));
    }

    /// <summary>
    ///     Proves that a CSS weight of a request selects the face of that weight in the resolved family, and that the
    ///     weights that the bold flag stands for (400 and 700) select the faces that the flag selects.
    /// </summary>
    [Fact]
    public void FontsPackage_Resolve_WeightRequest_SelectsFaceOfThatWeight()
    {
        // Arrange: a resolver over the standard chain (no installed font) and the Montserrat faces by weight
        var resolver = Resolver();

        // Act: resolve each weight that Montserrat has, and the weights that the bold flag stands for
        var light = resolver.Resolve("Montserrat", 300, false, out var lightFailure);
        var regular = resolver.Resolve("Montserrat", 400, false, out _);
        var bold = resolver.Resolve("Montserrat", 700, false, out _);
        var extraBold = resolver.Resolve("Montserrat", 800, false, out _);
        var boldItalic = resolver.Resolve("Montserrat", 700, true, out _);
        var flagRegular = resolver.Resolve("Montserrat", false, false, out _);
        var flagBold = resolver.Resolve("Montserrat", true, false, out _);

        // Assert: each weight gives its own face, the resolved weight reports it, and 400 and 700 equal the bold flag
        Assert.Equal(MontserratFonts.Light, light.Face);
        Assert.Equal(300, light.Weight);
        Assert.Null(lightFailure);
        Assert.Equal(MontserratFonts.Regular, regular.Face);
        Assert.Equal(MontserratFonts.Bold, bold.Face);
        Assert.Equal(MontserratFonts.ExtraBold, extraBold.Face);
        Assert.Equal(800, extraBold.Weight);
        Assert.Equal(MontserratFonts.BoldItalic, boldItalic.Face);
        Assert.Equal(flagRegular.Face, regular.Face);
        Assert.Equal(flagBold.Face, bold.Face);
    }

    /// <summary>
    ///     Proves that a weight that the resolved family lacks selects the nearest face by the CSS Fonts Level 4 rule:
    ///     lighter faces first below 400, the regular face for 500, heavier faces first above 500, and the italic face of
    ///     the family for an italic request that it has only at one weight.
    /// </summary>
    [Fact]
    public void FontsPackage_Resolve_WeightMissingFromFamily_SelectsNearestWeightByCss()
    {
        // Arrange: a resolver over the standard chain
        var resolver = Resolver();

        // Act and assert: Montserrat (300, 400, 700, 800) for the weights between and beyond its faces
        Assert.Equal(MontserratFonts.Light, resolver.Resolve("Montserrat", 100, false, out _).Face);
        Assert.Equal(MontserratFonts.Light, resolver.Resolve("Montserrat", 200, false, out _).Face);
        Assert.Equal(MontserratFonts.Light, resolver.Resolve("Montserrat", 350, false, out _).Face);
        Assert.Equal(MontserratFonts.Regular, resolver.Resolve("Montserrat", 450, false, out _).Face);
        Assert.Equal(MontserratFonts.Regular, resolver.Resolve("Montserrat", 500, false, out _).Face);
        Assert.Equal(MontserratFonts.Bold, resolver.Resolve("Montserrat", 600, false, out _).Face);
        Assert.Equal(MontserratFonts.ExtraBold, resolver.Resolve("Montserrat", 900, false, out _).Face);

        // Act and assert: Montserrat italic exists at 400 and 700 only
        Assert.Equal(MontserratFonts.Italic, resolver.Resolve("Montserrat", 300, true, out _).Face);
        Assert.Equal(MontserratFonts.BoldItalic, resolver.Resolve("Montserrat", 800, true, out _).Face);

        // Act and assert: Liberation Sans (400, 700) takes regular up to 500 and bold from 600, and 550 the heavier face
        Assert.Equal(LiberationFonts.SansRegular, resolver.Resolve("Liberation Sans", 300, false, out _).Face);
        Assert.Equal(LiberationFonts.SansRegular, resolver.Resolve("Liberation Sans", 500, false, out _).Face);
        Assert.Equal(LiberationFonts.SansBold, resolver.Resolve("Liberation Sans", 550, false, out _).Face);
        Assert.Equal(LiberationFonts.SansBold, resolver.Resolve("Liberation Sans", 600, false, out _).Face);
        Assert.Equal(LiberationFonts.SansBold, resolver.Resolve("Liberation Sans", 900, false, out _).Face);
    }

    /// <summary>
    ///     Proves that the default face of a weight is the Liberation face of the nearest weight, the faces that the bold
    ///     flag gives at 400 and 700.
    /// </summary>
    [Fact]
    public void FontsPackage_FindDefault_Weight_GivesNearestLiberationFace()
    {
        // Arrange: the standard chain
        var chain = FontChain.Standard;

        // Act and assert: 400 and 700 are the regular and bold faces of the flags, for every design and italic
        foreach (var (serif, fixedPitch) in new[] { (false, false), (true, false), (false, true) })
        {
            foreach (var italic in new[] { false, true })
            {
                Assert.Equal(chain.FindDefault(serif, fixedPitch, false, italic), chain.FindDefault(serif, fixedPitch, 400, italic));
                Assert.Equal(chain.FindDefault(serif, fixedPitch, true, italic), chain.FindDefault(serif, fixedPitch, 700, italic));
                Assert.Equal(chain.FindDefault(serif, fixedPitch, false, italic), chain.FindDefault(serif, fixedPitch, 300, italic));
                Assert.Equal(chain.FindDefault(serif, fixedPitch, true, italic), chain.FindDefault(serif, fixedPitch, 800, italic));
            }
        }
    }

    /// <summary>
    ///     Proves that the bold and italic flags of a request select the matching style of the resolved family.
    /// </summary>
    [Fact]
    public void FontsPackage_Resolve_BoldItalicRequest_SelectsStyledFace()
    {
        // Arrange: a resolver over the standard chain
        var resolver = Resolver();

        // Act: resolve a bold italic request
        var resolved = resolver.Resolve("Liberation Mono", true, true, out var failure);

        // Assert: the bold italic face of the family is chosen, and the parsed font has that style
        var font = FontChain.LoadResolved(resolved);
        Assert.Equal(LiberationFonts.MonoBoldItalic, resolved.Face);
        Assert.True(resolved.Bold);
        Assert.True(resolved.Italic);
        Assert.Null(failure);
        Assert.True(font.IsBold);
        Assert.True(font.IsItalic);
        Assert.True(font.IsFixedPitch);
    }

    /// <summary>
    ///     Proves that the generic CSS keywords resolve to the Liberation face of their design.
    /// </summary>
    [Theory]
    [InlineData("sans-serif", "Liberation Sans")]
    [InlineData("serif", "Liberation Serif")]
    [InlineData("monospace", "Liberation Mono")]
    public void FontsPackage_Resolve_GenericKeyword_MapsToLiberationFace(string keyword, string expectedFamily)
    {
        // Arrange: a resolver with the default options (no alias mapping is needed for a CSS keyword)
        var resolver = Resolver();

        // Act: resolve the keyword
        var resolved = resolver.Resolve(keyword, false, false, out var failure);

        // Assert: the regular face of the Liberation family of the design, without a failure
        Assert.Equal(expectedFamily, resolved.Face.Family);
        Assert.Equal(FontSource.Bundled, resolved.Source);
        Assert.Null(failure);
    }

    /// <summary>
    ///     Proves that the common aliases resolve to the Liberation faces when the option is set.
    /// </summary>
    [Theory]
    [InlineData("Arial", "Liberation Sans")]
    [InlineData("Helvetica", "Liberation Sans")]
    [InlineData("Times New Roman", "Liberation Serif")]
    [InlineData("Courier New", "Liberation Mono")]
    public void FontsPackage_Resolve_CommonAliasWithOptionSet_MapsToLiberationFace(string alias, string expectedFamily)
    {
        // Arrange: a resolver that maps the common aliases
        var mapping = Resolver(new FontResolverOptions { MapCommonAliasesToBundled = true });

        // Act: resolve the alias
        var mapped = mapping.Resolve(alias, false, false, out var failure);

        // Assert: the resolver finds the Liberation face of the design of the alias, without a failure
        Assert.Equal(expectedFamily, mapped.Face.Family);
        Assert.Null(failure);
    }

    /// <summary>
    ///     Proves that the common aliases are not mapped unless the option is set.
    /// </summary>
    [Theory]
    [InlineData("Arial")]
    [InlineData("Helvetica")]
    [InlineData("Times New Roman")]
    [InlineData("Courier New")]
    public void FontsPackage_Resolve_CommonAliasWithOptionNotSet_ReportsFailureAndGivesDefaultFace(string alias)
    {
        // Arrange: a resolver with the default options
        var plain = Resolver();

        // Act: resolve the alias
        var unmapped = plain.Resolve(alias, false, false, out var failure);

        // Assert: the family is reported as not found and the default face is given
        Assert.NotNull(failure);
        Assert.Equal(LiberationFonts.SansRegular, unmapped.Face);
    }

    /// <summary>
    ///     Proves that an unknown family reports a failure text.
    /// </summary>
    [Fact]
    public void FontsPackage_Resolve_UnknownFamily_ReportsFailureText()
    {
        // Arrange: a resolver over the standard chain
        var resolver = Resolver();

        // Act: resolve a family that exists nowhere, regular and bold
        resolver.Resolve("No Such Family 7f3a", false, false, out var failure);
        resolver.Resolve("No Such Family 7f3a", true, false, out var boldFailure);

        // Assert: a failure text is reported for both
        Assert.False(string.IsNullOrEmpty(failure));
        Assert.False(string.IsNullOrEmpty(boldFailure));
    }

    /// <summary>
    ///     Proves that an unknown family gives the default face of the requested style.
    /// </summary>
    [Fact]
    public void FontsPackage_Resolve_UnknownFamily_GivesDefaultFaceOfRequestedStyle()
    {
        // Arrange: a resolver over the standard chain
        var resolver = Resolver();

        // Act: resolve a family that exists nowhere, regular and bold
        var regular = resolver.Resolve("No Such Family 7f3a", false, false, out _);
        var bold = resolver.Resolve("No Such Family 7f3a", true, false, out _);

        // Assert: the default Liberation Sans face of the style is used
        Assert.Equal(LiberationFonts.SansRegular, regular.Face);
        Assert.Equal(LiberationFonts.SansBold, bold.Face);
        Assert.Same(TrueTypeFont.Load(LiberationFonts.SansRegular), FontChain.LoadResolved(regular));
    }

    /// <summary>
    ///     Proves that an empty family list resolves to the default face without a failure.
    /// </summary>
    [Fact]
    public void FontsPackage_Resolve_EmptyFamilyList_GivesDefaultFace()
    {
        // Arrange: a resolver over the standard chain
        var resolver = Resolver();

        // Act: resolve null and an empty list
        var fromNull = resolver.Resolve(null, false, false, out var nullFailure);
        var fromEmpty = resolver.Resolve(string.Empty, false, false, out var emptyFailure);

        // Assert: both give the default face
        Assert.Equal(LiberationFonts.SansRegular, fromNull.Face);
        Assert.Equal(LiberationFonts.SansRegular, fromEmpty.Face);
        Assert.Null(nullFailure);
        Assert.Null(emptyFailure);
    }

    /// <summary>
    ///     Proves that installed fonts are never used unless the resolver option asks for them.
    /// </summary>
    [Fact]
    public void FontsPackage_Resolve_SystemFontsNotRequested_NeverUsesInstalledFont()
    {
        // Arrange: the installed fonts of this machine (none on some machines) and a default resolver
        var resolver = Resolver();
        var families = SystemFontCatalog.Faces.Select(face => face.Family).Distinct().Take(25).ToList();

        // Act and assert: no family of an installed font resolves to a system face
        foreach (var resolved in families.Select(family => resolver.Resolve(family, false, false, out _)))
        {
            Assert.NotEqual(FontSource.System, resolved.Source);
        }
    }

    /// <summary>
    ///     Proves that an installed font is found by its family name when the resolver option asks for system fonts.
    /// </summary>
    [Fact]
    public void FontsPackage_Resolve_SystemFontsRequested_FindsInstalledFontByFamily()
    {
        // Arrange: an installed family that is neither a chain family nor a generic family or alias; on a machine
        // without such a font the request is a family that cannot be found
        var installed = SystemFontCatalog.Faces
            .Where(face => !ChainFamilies.Contains(face.Family, StringComparer.OrdinalIgnoreCase)
                && !GenericFontFamilies.TryClassify(face.Family, true, out _, out _))
            .Select(face => face.Family)
            .FirstOrDefault();
        var resolver = Resolver(new FontResolverOptions { UseSystemFonts = true });

        // Act: resolve the family
        var resolved = resolver.Resolve(installed ?? "No Such Family 7f3a", false, false, out var failure);

        // Assert: an installed family resolves to a system face; otherwise the failure and the default face are reported
        if (installed is null)
        {
            Assert.NotNull(failure);
            Assert.Equal(LiberationFonts.SansRegular, resolved.Face);
        }
        else
        {
            Assert.Equal(FontSource.System, resolved.Source);
            Assert.Equal(installed, resolved.Family, ignoreCase: true);
            Assert.Null(failure);
        }
    }

    /// <summary>
    ///     Proves that the standard chain has the documented family order.
    /// </summary>
    [Fact]
    public void FontsPackage_CreateStandard_Collections_GivesDocumentedFamilyOrder()
    {
        // Arrange: the five collections in the documented order
        var forward = Collections();

        // Act: create the chain
        var chain = FontFallbackChain.CreateStandard(forward);

        // Assert: the families in stage order are the documented ones with Montserrat after them, one stage for each of the
        // six designs, and CanvasNet's own chain is that chain
        var families = chain.Faces.Select(face => face.Family).Distinct().ToArray();
        Assert.Equal(ChainFamilies, families);
        Assert.Equal(StandardFamilies, FontFallbackChain.StandardFamilyOrder);
        Assert.Equal(7, chain.StageCount);
        Assert.Equal(26, chain.Faces.Count);
        Assert.Equal(chain.Faces, FontChain.Standard.Faces);
    }

    /// <summary>
    ///     Proves that the standard chain does not depend on the order of the collections it is created from.
    /// </summary>
    [Fact]
    public void FontsPackage_CreateStandard_ReversedCollections_GivesSameChain()
    {
        // Arrange: the six collections in the documented order and in the reverse order
        var forward = Collections();
        var backward = forward.Reverse().ToArray();

        // Act: create the chains
        var chain = FontFallbackChain.CreateStandard(forward);
        var reversed = FontFallbackChain.CreateStandard(backward);

        // Assert: the faces and their order are the same
        Assert.Equal(chain.Faces, reversed.Faces);
        Assert.Equal(ChainFamilies, reversed.Faces.Select(face => face.Family).Distinct().ToArray());
    }

    /// <summary>
    ///     Proves that where two stages cover a character, the earlier stage of the chain supplies it.
    /// </summary>
    [Fact]
    public void FontsPackage_CreateStandard_CharacterCoveredByTwoStages_EarlierStageWins()
    {
        // Arrange: U+2713 (check mark), which Noto Sans Math and Noto Sans Symbols 2 both cover
        Assert.True(NotoMathFonts.Math.Covers(0x2713));
        Assert.True(NotoSymbolsFonts.Symbols2.Covers(0x2713));

        // Act: resolve it for a Liberation primary through the package and through CanvasNet
        var resolution = DemaConsulting.Fonts.GlyphFallback.Resolve(LiberationFonts.SansRegular, 0x2713, FontChain.Standard);
        var (font, glyph) = FontChain.Resolve(TrueTypeFont.Load(LiberationFonts.SansRegular), 0x2713);

        // Assert: Noto Sans Math, the earlier stage, supplies the glyph in both
        Assert.Equal(NotoMathFonts.Math, resolution.Face);
        Assert.Same(TrueTypeFont.Load(NotoMathFonts.Math), font);
        Assert.NotEqual(0, glyph);
    }

    /// <summary>
    ///     Proves that the default face is the Liberation face of the design and style, for all 16 combinations.
    /// </summary>
    [Theory]
    [MemberData(nameof(DesignAndStyleCombinations))]
    public void FontsPackage_FindDefault_DesignAndStyle_GivesLiberationFace(bool serif, bool fixedPitch, bool bold, bool italic)
    {
        // Arrange: the Liberation face that matches the design (monospace wins over serif) and the style
        var expected = LiberationFace(serif, fixedPitch, bold, italic);

        // Act: find the default of the standard chain and load the default the way CanvasNet's text paths do
        var found = FontChain.Standard.FindDefault(serif, fixedPitch, bold, italic);
        var font = FontChain.LoadDefault(serif, fixedPitch, bold, italic);

        // Assert: the face is the expected one and its parsed font has the style and the pitch
        Assert.Equal(expected, found);
        Assert.Same(TrueTypeFont.Load(expected), font);
        Assert.Equal(bold, font.IsBold);
        Assert.Equal(italic, font.IsItalic);
        Assert.Equal(fixedPitch, font.IsFixedPitch);
    }

    /// <summary>
    ///     Proves that the candidates of a face are the best face of each later stage and never the face itself.
    /// </summary>
    [Fact]
    public void FontsPackage_GetCandidates_Face_GivesBestFacePerStageWithoutTheFace()
    {
        // Arrange: a face of the first stage, and a face of a later stage
        var chain = FontChain.Standard;

        // Act: get the candidates of a bold Liberation Serif and of Noto Sans
        var forSerifBold = chain.GetCandidates(LiberationFonts.SerifBold);
        var forNotoSans = chain.GetCandidates(NotoSansFonts.Regular);

        // Assert: the face's own stage offers nothing for the serif face; the other stages follow in order, and the
        // Noto Sans stage offers its bold face (the best face of the stage for a bold face) since 0.2.0
        Assert.Equal(
            [NotoSansFonts.Bold, NotoMathFonts.Math, NotoSymbolsFonts.Symbols, NotoSymbolsFonts.Symbols2, NotoEmojiFonts.Regular, MontserratFonts.Bold],
            forSerifBold);

        // Assert: Noto Sans gets the regular Liberation Sans first (the design and style of a sans-serif regular face)
        Assert.Equal(LiberationFonts.SansRegular, forNotoSans[0]);
        Assert.DoesNotContain(NotoSansFonts.Regular, forNotoSans);
        Assert.Equal(6, forNotoSans.Count);
    }

    /// <summary>
    ///     Proves that the candidates for design and style flags offer the Liberation face of that design first.
    /// </summary>
    [Fact]
    public void FontsPackage_GetCandidates_DesignAndStyleFlags_GivesLiberationFaceFirst()
    {
        // Arrange: the standard chain
        var chain = FontChain.Standard;

        // Act: get the candidates for a bold monospace, an italic serif, and a plain sans design
        var mono = chain.GetCandidates(serif: false, fixedPitch: true, bold: true, italic: false);
        var serif = chain.GetCandidates(serif: true, fixedPitch: false, bold: false, italic: true);
        var sans = chain.GetCandidates(serif: false, fixedPitch: false, bold: false, italic: false);

        // Assert: the first candidate is the Liberation face of the flags, then the later stages in order
        Assert.Equal(LiberationFonts.MonoBold, mono[0]);
        Assert.Equal(LiberationFonts.SerifItalic, serif[0]);
        Assert.Equal(LiberationFonts.SansRegular, sans[0]);
        Assert.Equal(7, sans.Count);
        Assert.Equal(
            [NotoSansFonts.Regular, NotoMathFonts.Math, NotoSymbolsFonts.Symbols, NotoSymbolsFonts.Symbols2, NotoEmojiFonts.Regular, MontserratFonts.Regular],
            sans.Skip(1));
    }

    /// <summary>
    ///     Proves that a font CanvasNet parsed itself (not from a face) falls back by its own design and style flags.
    /// </summary>
    [Fact]
    public void FontsPackage_GetCandidates_FontWithoutFace_FallsBackToLiberationByItsFlags()
    {
        // Arrange: an emoji font parsed from a stream, so that CanvasNet has no face for it
        using var stream = NotoEmojiFonts.Regular.Open();
        var primary = TrueTypeFont.Load(stream, NotoEmojiFonts.Regular.FaceIndex);
        Assert.Equal(0, primary.GetGlyphIndex(0xE9));

        // Act: resolve a Latin letter with an accent that the primary font lacks
        var (font, glyph) = FontChain.Resolve(primary, 0xE9);

        // Assert: the first candidate that covers it is the regular Liberation Sans, the face of a sans-serif regular font
        Assert.Same(TrueTypeFont.Load(LiberationFonts.SansRegular), font);
        Assert.Equal(font.GetGlyphIndex(0xE9), glyph);
        Assert.NotEqual(0, glyph);
    }

    /// <summary>
    ///     Proves that a character the primary face covers stays with the primary face.
    /// </summary>
    [Fact]
    public void FontsPackage_Resolve_CharacterCoveredByPrimary_KeepsPrimaryFace()
    {
        // Arrange: a bold Liberation Serif primary
        var primary = LiberationFonts.SerifBold;

        // Act: resolve a Latin letter through the package and through CanvasNet
        var resolution = DemaConsulting.Fonts.GlyphFallback.Resolve(primary, 'A', FontChain.Standard);
        var (font, glyph) = FontChain.Resolve(TrueTypeFont.Load(primary), 'A');

        // Assert: the primary face (and font) is kept, covered
        Assert.Equal(primary, resolution.Face);
        Assert.True(resolution.IsCovered);
        Assert.Same(TrueTypeFont.Load(primary), font);
        Assert.NotEqual(0, glyph);
    }

    /// <summary>
    ///     Proves that a character the primary face lacks is supplied by the first chain face that covers it, and that
    ///     the text renderer measures it with that face.
    /// </summary>
    [Fact]
    public void FontsPackage_Resolve_CharacterMissingFromPrimary_UsesCoveringChainFaceInTextRenderer()
    {
        // Arrange: U+221D (proportional to) is covered by Noto Sans Math but not by Liberation Sans
        var primary = LiberationFonts.SansRegular;
        var math = TrueTypeFont.Load(NotoMathFonts.Math);
        Assert.False(primary.Covers(0x221D));
        const float size = 20f;

        // Act: resolve it through the package, then measure it with the text renderer
        var resolution = DemaConsulting.Fonts.GlyphFallback.Resolve(primary, 0x221D, FontChain.Standard);
        var width = TextRenderer.MeasureText("\u221D", TrueTypeFont.Load(primary), size).Width;

        // Assert: Noto Sans Math is chosen, covered, and the rendered width is that face's advance at the size
        Assert.Equal(NotoMathFonts.Math, resolution.Face);
        Assert.True(resolution.IsCovered);
        var expected = math.GetAdvanceWidth(math.GetGlyphIndex(0x221D)) * size / math.UnitsPerEm;
        Assert.Equal(expected, width, 3);
    }

    /// <summary>
    ///     Proves that the fallback follows the bold style of the primary face where the chain has it.
    /// </summary>
    [Fact]
    public void FontsPackage_Resolve_StyledPrimary_FallbackFollowsPrimaryStyleInLiberation()
    {
        // Arrange: an emoji face that is given the bold italic style (the chain's other fonts are regular only), and a
        // letter that it lacks
        var regularPrimary = NotoEmojiFonts.Regular;
        var boldItalicPrimary = NotoEmojiFonts.Regular.WithStyle(true, true);
        Assert.False(regularPrimary.Covers(0xE9));

        // Act: resolve the letter for both
        var regular = DemaConsulting.Fonts.GlyphFallback.Resolve(regularPrimary, 0xE9, FontChain.Standard);
        var boldItalic = DemaConsulting.Fonts.GlyphFallback.Resolve(boldItalicPrimary, 0xE9, FontChain.Standard);

        // Assert: the Liberation stage supplies the face of the primary's style
        Assert.Equal(LiberationFonts.SansRegular, regular.Face);
        Assert.Equal(LiberationFonts.SansBoldItalic, boldItalic.Face);
        Assert.True(boldItalic.IsCovered);
    }

    /// <summary>
    ///     Proves that a character that no chain face covers stays with the primary face, uncovered, and the text
    ///     renderer draws the primary font's missing-glyph box.
    /// </summary>
    [Fact]
    public void FontsPackage_Resolve_CharacterNoFaceCovers_StaysUncoveredWithPrimary()
    {
        // Arrange: a character that no font of the chain covers
        var primary = LiberationFonts.SansRegular;
        var font = TrueTypeFont.Load(primary);

        // Act: resolve it through the package and through CanvasNet
        var resolution = DemaConsulting.Fonts.GlyphFallback.Resolve(primary, UncoveredCodePoint, FontChain.Standard);
        var (resolvedFont, glyph) = FontChain.Resolve(font, UncoveredCodePoint);

        // Assert: the primary face is returned, uncovered, and the font is the primary font with glyph 0
        Assert.Equal(primary, resolution.Face);
        Assert.False(resolution.IsCovered);
        Assert.Same(font, resolvedFont);
        Assert.Equal(0, glyph);
    }

    /// <summary>
    ///     Proves that characters without a visible glyph are never replaced by a fallback face.
    /// </summary>
    [Theory]
    [InlineData(0x200D)]
    [InlineData(0xFE0F)]
    [InlineData(0x202E)]
    [InlineData(0x0007)]
    public void FontsPackage_Resolve_IgnorableCharacter_IsNeverReplacedByFallback(int codePoint)
    {
        // Arrange: a primary that does not map the invisible character
        var primary = NotoSymbolsFonts.Symbols;
        Assert.False(primary.Covers(codePoint));

        // Act: resolve it
        var resolution = DemaConsulting.Fonts.GlyphFallback.Resolve(primary, codePoint, FontChain.Standard);

        // Assert: the primary face is kept, uncovered, and the character is reported as ignorable and not needing a glyph
        Assert.Equal(primary, resolution.Face);
        Assert.False(resolution.IsCovered);
        Assert.True(DemaConsulting.Fonts.GlyphFallback.IsIgnorable(codePoint));
        Assert.False(DemaConsulting.Fonts.GlyphFallback.NeedsGlyph(codePoint));
    }

    /// <summary>
    ///     Proves that visible characters need a glyph and are not ignorable.
    /// </summary>
    [Theory]
    [InlineData('A')]
    [InlineData(0x221D)]
    [InlineData(0x1F600)]
    public void FontsPackage_NeedsGlyph_VisibleCharacter_NeedsGlyphAndIsNotIgnorable(int codePoint)
    {
        // Act: classify the code point
        var needs = DemaConsulting.Fonts.GlyphFallback.NeedsGlyph(codePoint);
        var ignored = DemaConsulting.Fonts.GlyphFallback.IsIgnorable(codePoint);

        // Assert: it needs a glyph and is not ignorable
        Assert.True(needs);
        Assert.False(ignored);
    }

    /// <summary>
    ///     Proves that white space is not ignorable but needs no glyph.
    /// </summary>
    [Theory]
    [InlineData(' ')]
    [InlineData('\t')]
    [InlineData(0x00A0)]
    public void FontsPackage_NeedsGlyph_WhiteSpace_NeedsNoGlyphAndIsNotIgnorable(int codePoint)
    {
        // Act: classify the code point
        var needs = DemaConsulting.Fonts.GlyphFallback.NeedsGlyph(codePoint);
        var ignored = DemaConsulting.Fonts.GlyphFallback.IsIgnorable(codePoint);

        // Assert: it needs no glyph and is not ignorable
        Assert.False(needs);
        Assert.False(ignored);
    }

    /// <summary>
    ///     Proves that format characters, variation selectors, surrogates, non-characters and out-of-range values are
    ///     ignorable and need no glyph.
    /// </summary>
    [Theory]
    [InlineData(0x200B)]
    [InlineData(0x200D)]
    [InlineData(0xFE0F)]
    [InlineData(0x00AD)]
    [InlineData(0xFEFF)]
    [InlineData(0x0007)]
    [InlineData(0xD800)]
    [InlineData(0x110000)]
    [InlineData(-1)]
    public void FontsPackage_IsIgnorable_InvisibleCodePoint_IsIgnorableAndNeedsNoGlyph(int codePoint)
    {
        // Act: classify the code point
        var needs = DemaConsulting.Fonts.GlyphFallback.NeedsGlyph(codePoint);
        var ignored = DemaConsulting.Fonts.GlyphFallback.IsIgnorable(codePoint);

        // Assert: it is ignorable and needs no glyph
        Assert.False(needs);
        Assert.True(ignored);
    }

    /// <summary>
    ///     Proves that an ignorable character takes no advance in the text renderer.
    /// </summary>
    [Fact]
    public void FontsPackage_IsIgnorable_JoinerAndVariationSelector_TakeNoAdvanceInTextRenderer()
    {
        // Arrange: the same text with and without invisible characters
        var font = TrueTypeFont.Load(LiberationFonts.SansRegular);

        // Act: measure both
        var plain = TextRenderer.MeasureText("ab", font, 16f).Width;
        var withInvisible = TextRenderer.MeasureText("a\u200D\uFE0Fb\u202E", font, 16f).Width;

        // Assert: the widths agree
        Assert.Equal(plain, withInvisible, 4);
    }

    /// <summary>
    ///     Proves that the runs of a text follow each other without a gap and together hold every character.
    /// </summary>
    [Fact]
    public void FontsPackage_SplitRuns_MixedText_RunsAreContiguousAndCoverText()
    {
        // Arrange: a text with a Latin part, a math operator, and an emoji (a surrogate pair)
        const string text = "ab\u221Dcd\U0001F600e";

        // Act: split the text
        var runs = DemaConsulting.Fonts.GlyphFallback.SplitRuns(LiberationFonts.SansRegular, text, FontChain.Standard);

        // Assert: the runs are contiguous, not empty, and cover the whole text
        var next = 0;
        foreach (var run in runs)
        {
            Assert.Equal(next, run.Start);
            Assert.True(run.Length > 0);
            next += run.Length;
        }

        Assert.Equal(text.Length, next);
        Assert.Equal(["ab", "\u221D", "cd"], runs.Take(3).Select(run => text.Substring(run.Start, run.Length)));
    }

    /// <summary>
    ///     Proves that each run has the face that the resolution of its characters gives.
    /// </summary>
    [Fact]
    public void FontsPackage_SplitRuns_MixedText_RunsHaveResolvedFaces()
    {
        // Arrange: a text with a Latin part, a math operator, and an emoji
        const string text = "ab\u221Dcd\U0001F600e";
        var primary = LiberationFonts.SansRegular;

        // Act: split the text
        var runs = DemaConsulting.Fonts.GlyphFallback.SplitRuns(primary, text, FontChain.Standard);

        // Assert: each run has the face that CanvasNet resolves for its characters
        Assert.Equal(
            [LiberationFonts.SansRegular, NotoMathFonts.Math, LiberationFonts.SansRegular],
            runs.Take(3).Select(run => run.Face));
        Assert.All(runs, run => Assert.True(run.IsCovered));
        var emojiRun = Assert.Single(runs, run => run.Face.Equals(NotoEmojiFonts.Regular));
        Assert.Equal("\U0001F600", text.Substring(emojiRun.Start, emojiRun.Length));
        foreach (var run in runs)
        {
            var codePoint = char.ConvertToUtf32(text, run.Start);
            var (font, _) = FontChain.Resolve(TrueTypeFont.Load(primary), codePoint);
            Assert.Same(TrueTypeFont.Load(run.Face), font);
        }
    }

    /// <summary>
    ///     Proves that a surrogate pair is never cut apart by a run boundary.
    /// </summary>
    [Fact]
    public void FontsPackage_SplitRuns_SurrogatePairEmoji_StaysInOneRun()
    {
        // Arrange: an emoji (a surrogate pair) between two Latin letters
        const string text = "a\U0001F600b";

        // Act: split the text
        var runs = DemaConsulting.Fonts.GlyphFallback.SplitRuns(LiberationFonts.SansRegular, text, FontChain.Standard);

        // Assert: both UTF-16 units of the emoji are in one run of the emoji face
        Assert.Equal(3, runs.Count);
        Assert.Equal("\U0001F600", text.Substring(runs[1].Start, runs[1].Length));
        Assert.Equal(NotoEmojiFonts.Regular, runs[1].Face);
    }

    /// <summary>
    ///     Proves that a combining mark stays with the run of the character before it.
    /// </summary>
    [Fact]
    public void FontsPackage_SplitRuns_CombiningMark_StaysWithPreviousRun()
    {
        // Arrange: a math operator followed by a combining enclosing key cap (U+20E3)
        const string text = "a\u221D\u20E3b";

        // Act: split the text
        var runs = DemaConsulting.Fonts.GlyphFallback.SplitRuns(LiberationFonts.SansRegular, text, FontChain.Standard);

        // Assert: the operator run holds the mark, and the text ends in the primary face again
        Assert.Equal(3, runs.Count);
        Assert.Equal("\u221D\u20E3", text.Substring(runs[1].Start, runs[1].Length));
        Assert.Equal(LiberationFonts.SansRegular, runs[2].Face);
        Assert.Equal(text.Length, runs.Sum(run => run.Length));
    }

    /// <summary>
    ///     Proves that a joiner stays with the run of the character before it.
    /// </summary>
    [Fact]
    public void FontsPackage_SplitRuns_Joiner_StaysWithPreviousRun()
    {
        // Arrange: a math operator followed by a zero width joiner
        const string text = "a\u221D\u200Db";

        // Act: split the text
        var runs = DemaConsulting.Fonts.GlyphFallback.SplitRuns(LiberationFonts.SansRegular, text, FontChain.Standard);

        // Assert: the operator run holds the joiner, and the text ends in the primary face again
        Assert.Equal(3, runs.Count);
        Assert.Equal("\u221D\u200D", text.Substring(runs[1].Start, runs[1].Length));
        Assert.Equal(LiberationFonts.SansRegular, runs[2].Face);
        Assert.Equal(text.Length, runs.Sum(run => run.Length));
    }

    /// <summary>
    ///     Proves that an empty text has no runs.
    /// </summary>
    [Fact]
    public void FontsPackage_SplitRuns_EmptyText_GivesNoRuns()
    {
        // Act: split an empty text
        var none = DemaConsulting.Fonts.GlyphFallback.SplitRuns(LiberationFonts.SansRegular, string.Empty, FontChain.Standard);

        // Assert: no runs
        Assert.Empty(none);
    }

    /// <summary>
    ///     Proves that white space the primary face maps stays in a run of the primary face.
    /// </summary>
    [Fact]
    public void FontsPackage_SplitRuns_WhiteSpace_FollowsThePrimaryFace()
    {
        // Arrange: a text whose space sits between two fallback characters
        const string text = "\u221D \u221D";

        // Act: split the text
        var runs = DemaConsulting.Fonts.GlyphFallback.SplitRuns(LiberationFonts.SansRegular, text, FontChain.Standard);

        // Assert: the space is a run of the primary face between two math runs
        Assert.Equal(3, runs.Count);
        Assert.Equal(NotoMathFonts.Math, runs[0].Face);
        Assert.Equal(LiberationFonts.SansRegular, runs[1].Face);
        Assert.Equal(" ", text.Substring(runs[1].Start, runs[1].Length));
        Assert.Equal(NotoMathFonts.Math, runs[2].Face);
    }

    /// <summary>
    ///     Proves that FindMissing lists a character that no face covers, and that CanvasNet's own check agrees.
    /// </summary>
    [Fact]
    public void FontsPackage_FindMissing_UncoveredCharacter_IsListed()
    {
        // Arrange: a text with a covered fallback character and an uncovered one
        var text = "a\u221D\U0010FFFD b";

        // Act: find the missing characters through the package and through CanvasNet
        var missing = DemaConsulting.Fonts.GlyphFallback.FindMissing(LiberationFonts.SansRegular, text, FontChain.Standard);
        var canvasNetMissing = FontChain.FindMissing(TrueTypeFont.Load(LiberationFonts.SansRegular), text);

        // Assert: only the uncovered character is listed, by both
        Assert.Equal([UncoveredCodePoint], missing);
        Assert.Equal(missing, canvasNetMissing);
    }

    /// <summary>
    ///     Proves that FindMissing never lists a character without a visible glyph.
    /// </summary>
    [Fact]
    public void FontsPackage_FindMissing_InvisibleCharacter_IsNotListed()
    {
        // Arrange: a text with invisible characters and a covered fallback character
        var text = "a\u221D\u200D\uFE0F\u202E b";

        // Act: find the missing characters through the package and through CanvasNet
        var missing = DemaConsulting.Fonts.GlyphFallback.FindMissing(LiberationFonts.SansRegular, text, FontChain.Standard);
        var canvasNetMissing = FontChain.FindMissing(TrueTypeFont.Load(LiberationFonts.SansRegular), text);

        // Assert: nothing is listed, by both
        Assert.Empty(missing);
        Assert.Empty(canvasNetMissing);
    }

    /// <summary>
    ///     Proves that the coverage of a face agrees with the glyph mapping of its parsed font.
    /// </summary>
    [Fact]
    public void FontsPackage_Covers_EveryChainFace_AgreesWithParsedFontGlyphMapping()
    {
        // Arrange: the code points of the Basic Latin to symbol blocks, the private use and presentation forms, and the
        // emoji planes; and every face of the standard chain
        var codePoints = Enumerable.Range(0x20, 0x2FE0)
            .Concat(Enumerable.Range(0xE000, 0x2000))
            .Concat(Enumerable.Range(0x1F000, 0x1000))
            .ToArray();
        var disagreements = new List<string>();

        // Act: compare the face coverage with the glyph mapping of CanvasNet's parsed font
        foreach (var face in FontChain.Standard.Faces)
        {
            var font = TrueTypeFont.Load(face);
            disagreements.AddRange(codePoints
                .Where(codePoint => face.Covers(codePoint) != (font.GetGlyphIndex(codePoint) != 0))
                .Select(codePoint => $"{face.Family} {face.FileName} U+{codePoint:X4}"));
        }

        // Assert: no code point is mapped by one and not by the other
        Assert.Empty(disagreements);
    }

    /// <summary>
    ///     Proves that the coverage reports characters of each designed range, so that the agreement is not vacuous.
    /// </summary>
    [Fact]
    public void FontsPackage_Covers_DocumentedRanges_ReportedByTheOwningFaces()
    {
        // Arrange and act: nothing to arrange; the faces are the ones of the packages
        // Assert: Latin by Liberation, math by Noto Sans Math, dingbats by Noto Sans Symbols 2, emoji by Noto Emoji
        Assert.True(LiberationFonts.SansRegular.Covers('A'));
        Assert.True(NotoMathFonts.Math.Covers(0x221D));
        Assert.True(NotoSymbolsFonts.Symbols2.Covers(0x2713));
        Assert.True(NotoEmojiFonts.Regular.Covers(0x1F600));
        Assert.False(LiberationFonts.SansRegular.Covers(0x1F600));
        Assert.False(NotoEmojiFonts.Regular.Covers(UncoveredCodePoint));
    }

    /// <summary>
    ///     Proves that equal faces are equal, have equal hash codes, and share one parsed font.
    /// </summary>
    [Fact]
    public void FontsPackage_FontFace_EqualFaces_AreEqualAndShareParsedFont()
    {
        // Arrange: the same face reached by two routes
        var direct = LiberationFonts.SansBold;
        var found = LiberationFonts.Collection.Find("liberation sans", true, false);

        // Act and assert: equality and hash agree for the equal faces, and the parsed font is the same instance
        Assert.NotNull(found);
        Assert.Equal(direct, found);
        Assert.True(direct.Equals((object)found));
        Assert.Equal(direct.GetHashCode(), found.GetHashCode());
        Assert.Same(TrueTypeFont.Load(direct), TrueTypeFont.Load(found));
    }

    /// <summary>
    ///     Proves that a face with another family, style, or data is another face.
    /// </summary>
    [Fact]
    public void FontsPackage_FontFace_DifferentFaces_AreNotEqual()
    {
        // Arrange: a face with a changed style and a changed family
        var direct = LiberationFonts.SansBold;
        var restyled = LiberationFonts.SansBold.WithStyle(false, false);
        var renamed = LiberationFonts.SansBold.WithFamily("Brand");

        // Act and assert: the restyled and the renamed face differ, as do faces of different data
        Assert.NotEqual(direct, restyled);
        Assert.NotEqual(direct, renamed);
        Assert.NotEqual(LiberationFonts.SansBold, LiberationFonts.SansRegular);
        Assert.NotEqual(LiberationFonts.SansRegular, NotoSansFonts.Regular);
        Assert.False(direct.Equals(null));
    }

    /// <summary>
    ///     Proves that the font data of every face of the chain opens and parses into a font of the face's style.
    /// </summary>
    [Fact]
    public void FontsPackage_Open_EveryChainFace_ParsesIntoTrueTypeFont()
    {
        // Arrange and act: parse every face from its own stream and face index, and through the cached load
        foreach (var face in FontChain.Standard.Faces)
        {
            using var stream = face.Open();
            var font = TrueTypeFont.Load(stream, face.FaceIndex);
            var cached = TrueTypeFont.Load(face);

            // Assert: a usable font whose style flags are those of the face
            Assert.True(font.GlyphCount > 0, face.FileName);
            Assert.True(font.UnitsPerEm > 0, face.FileName);
            Assert.Equal(face.IsBold, font.IsBold);
            Assert.Equal(face.IsItalic, font.IsItalic);
            Assert.Equal(face.IsFixedPitch, font.IsFixedPitch);
            Assert.Equal(font.GlyphCount, cached.GlyphCount);
            Assert.Equal(font.GetGlyphIndex('A'), cached.GetGlyphIndex('A'));
        }
    }

    /// <summary>
    ///     Proves that the face index of an embedded face is zero and that its length agrees with its data.
    /// </summary>
    [Fact]
    public void FontsPackage_FaceData_EmbeddedFace_HasFaceIndexAndLength()
    {
        // Arrange: a face of a data package
        var face = NotoMathFonts.Math;

        // Act: read the data
        var bytes = face.ReadAllBytes();

        // Assert: face index 0 and a length that agrees with the bytes read
        Assert.Equal(0, face.FaceIndex);
        Assert.Equal(face.Length, bytes.Length);
    }

    /// <summary>
    ///     Proves that an embedded face reports the file name of its font.
    /// </summary>
    [Fact]
    public void FontsPackage_FaceData_EmbeddedFace_HasFileName()
    {
        // Arrange and act: a face of a data package
        var face = NotoMathFonts.Math;

        // Assert: the file name of the font
        Assert.Equal("NotoSansMath-Regular.ttf", face.FileName);
    }

    /// <summary>
    ///     Proves that an embedded face reports a checksum of its data.
    /// </summary>
    [Fact]
    public void FontsPackage_FaceData_EmbeddedFace_HasChecksum()
    {
        // Arrange and act: a face of a data package
        var face = NotoMathFonts.Math;

        // Assert: a 64-character checksum
        Assert.Equal(64, face.Sha256.Length);
    }

    /// <summary>
    ///     Proves that each of the six font collections exposes the SIL Open Font License text.
    /// </summary>
    [Fact]
    public void FontsPackage_Collection_EachDataPackage_ExposesLicenseText()
    {
        // Arrange: the collections of the six data packages
        var collections = Collections();

        // Act and assert: every collection has the license of the fonts and faces
        Assert.Equal(6, collections.Length);
        foreach (var collection in collections)
        {
            Assert.Contains("SIL OPEN FONT LICENSE", collection.LicenseText, StringComparison.OrdinalIgnoreCase);
            Assert.NotEmpty(collection.Faces);
        }
    }

    /// <summary>
    ///     Proves that each of the six font collections exposes a provenance document.
    /// </summary>
    [Fact]
    public void FontsPackage_Collection_EachDataPackage_ExposesProvenance()
    {
        // Arrange: the collections of the six data packages
        var collections = Collections();

        // Act and assert: every collection has a provenance document
        Assert.Equal(6, collections.Length);
        foreach (var collection in collections)
        {
            Assert.False(string.IsNullOrWhiteSpace(collection.Provenance), collection.Name);
        }
    }

    /// <summary>
    ///     Proves that every Liberation face reports the SPDX identifier of the SIL Open Font License with a Reserved
    ///     Font Name.
    /// </summary>
    [Fact]
    public void FontsPackage_License_EveryLiberationFace_ReportsOpenFontLicenseWithReservedFontName()
    {
        // Arrange and act: the Liberation faces of the standard chain
        var faces = FontChain.Standard.Faces.Where(face => face.Family.StartsWith("Liberation", StringComparison.Ordinal)).ToArray();

        // Assert: all twelve report OFL-1.1-RFN
        Assert.Equal(12, faces.Length);
        Assert.All(faces, face => Assert.Equal("OFL-1.1-RFN", face.License));
    }

    /// <summary>
    ///     Proves that every Noto face reports the SPDX identifier of the SIL Open Font License without a Reserved
    ///     Font Name.
    /// </summary>
    [Fact]
    public void FontsPackage_License_EveryNotoFace_ReportsOpenFontLicenseWithoutReservedFontName()
    {
        // Arrange and act: the Noto faces of the standard chain
        var faces = FontChain.Standard.Faces.Where(face => face.Family.StartsWith("Noto", StringComparison.Ordinal)).ToArray();

        // Assert: all eight (Noto Sans Regular, Bold, Italic, and Bold Italic, then Math, Symbols, Symbols 2, and Emoji)
        // report OFL-1.1-no-RFN
        Assert.Equal(8, faces.Length);
        Assert.All(faces, face => Assert.Equal("OFL-1.1-no-RFN", face.License));
    }

    /// <summary>
    ///     Proves that every Montserrat face reports the SPDX identifier of the SIL Open Font License without a Reserved
    ///     Font Name.
    /// </summary>
    [Fact]
    public void FontsPackage_License_EveryMontserratFace_ReportsOpenFontLicenseWithoutReservedFontName()
    {
        // Arrange and act: the Montserrat faces of the standard chain
        var faces = FontChain.Standard.Faces.Where(face => face.Family == MontserratFonts.Family).ToArray();

        // Assert: all six report OFL-1.1-no-RFN, as the package says
        Assert.Equal(6, faces.Length);
        Assert.All(faces, face => Assert.Equal("OFL-1.1-no-RFN", face.License));
    }

    /// <summary>
    ///     Proves that the Montserrat collection offers the Light, Regular, Bold, ExtraBold, Italic, and Bold Italic faces
    ///     of the family, with the weights of their names.
    /// </summary>
    [Fact]
    public void FontsPackage_Montserrat_Collection_OffersSixFacesWithTheirWeights()
    {
        // Arrange and act: the collection of the package and its faces by family, weight, and style
        var faces = MontserratFonts.Collection.Faces;
        var light = MontserratFonts.Collection.Find("Montserrat", 300, false);
        var regular = MontserratFonts.Collection.Find("Montserrat", 400, false);
        var bold = MontserratFonts.Collection.Find("Montserrat", 700, false);
        var extraBold = MontserratFonts.Collection.Find("Montserrat", 800, false);
        var italic = MontserratFonts.Collection.Find("Montserrat", 400, true);
        var boldItalic = MontserratFonts.Collection.Find("Montserrat", 700, true);

        // Assert: six faces of one family, each found by its own weight and style, and parsed by CanvasNet
        Assert.Equal(6, faces.Count);
        Assert.All(faces, face => Assert.Equal("Montserrat", face.Family));
        Assert.Equal(MontserratFonts.Light, light);
        Assert.Equal(MontserratFonts.Regular, regular);
        Assert.Equal(MontserratFonts.Bold, bold);
        Assert.Equal(MontserratFonts.ExtraBold, extraBold);
        Assert.Equal(MontserratFonts.Italic, italic);
        Assert.Equal(MontserratFonts.BoldItalic, boldItalic);
        Assert.Equal([300, 400, 700, 800, 400, 700], new[] { light, regular, bold, extraBold, italic, boldItalic }.Select(face => face!.Weight));
        Assert.All(faces, face => Assert.NotEqual(0, TrueTypeFont.Load(face).GetGlyphIndex('H')));
    }
}
