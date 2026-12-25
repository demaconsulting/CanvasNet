using DemaConsulting.CanvasNet.Fonts;
using DemaConsulting.CanvasNet.Tests.TestSupport;
using DemaConsulting.Fonts;
using DemaConsulting.Fonts.Liberation;
using DemaConsulting.Fonts.Montserrat;
using DemaConsulting.Fonts.NotoEmoji;
using DemaConsulting.Fonts.NotoMath;
using DemaConsulting.Fonts.NotoSymbols;

namespace DemaConsulting.CanvasNet.Tests.Fonts;

/// <summary>
///     Unit tests for the internal <see cref="FontChain"/> unit (the standard fallback chain, the default fonts, and the
///     glyph lookup of every text layout) and for <see cref="TrueTypeFont.Load(FontFace)"/>, which shares the cache that
///     <see cref="FontChain"/> loads through.
/// </summary>
public class FontChainTests
{
    /// <summary>
    ///     A code point that no font of the standard chain covers (the last private use character of plane 16).
    /// </summary>
    private const int UncoveredCodePoint = 0x10FFFD;

    /// <summary>
    ///     Gets the design and style combinations of <see cref="FontChain.LoadDefault(bool, bool, bool, bool)"/> with the Liberation family and
    ///     style they must give.
    /// </summary>
    public static TheoryData<bool, bool, bool, bool, string> DefaultFaceCombinations
    {
        get
        {
            var data = new TheoryData<bool, bool, bool, bool, string>();
            foreach (var serif in new[] { false, true })
            {
                foreach (var fixedPitch in new[] { false, true })
                {
                    foreach (var bold in new[] { false, true })
                    {
                        foreach (var italic in new[] { false, true })
                        {
                            // A fixed-pitch design wins over serif
                            var family = serif ? LiberationFonts.SerifFamily : LiberationFonts.SansFamily;
                            if (fixedPitch)
                            {
                                family = LiberationFonts.MonoFamily;
                            }

                            data.Add(serif, fixedPitch, bold, italic, family);
                        }
                    }
                }
            }

            return data;
        }
    }

    /// <summary>
    ///     Proves that the standard chain is the 26 faces of the six font packages in order: twelve Liberation faces,
    ///     then the four Noto Sans faces, Noto Sans Math, Noto Sans Symbols, Noto Sans Symbols 2, Noto Emoji, and the six
    ///     Montserrat faces last.
    /// </summary>
    [Fact]
    public void FontChain_Standard_HasPackageFacesInChainOrder()
    {
        // Act
        var faces = FontChain.Standard.Faces;
        var families = faces.Select(face => face.Family).Distinct().ToArray();

        // Assert
        Assert.Equal(26, faces.Count);
        string[] expected =
        [
            "Liberation Sans", "Liberation Serif", "Liberation Mono", "Noto Sans", "Noto Sans Math", "Noto Sans Symbols",
            "Noto Sans Symbols 2", "Noto Emoji", "Montserrat",
        ];
        Assert.Equal(expected, families);
        Assert.Equal(12, faces.Count(face => face.Family.StartsWith("Liberation", StringComparison.Ordinal)));
        Assert.Equal(6, faces.Count(face => face.Family == "Montserrat"));
        Assert.Same(FontChain.Standard, FontChain.Standard);
    }

    /// <summary>
    ///     Proves that the family Montserrat resolves to its own face from the standard chain alone (no installed font is
    ///     consulted by the default options), and that the glyph fallback of a Liberation face is unchanged by it.
    /// </summary>
    [Fact]
    public void FontChain_CreateResolver_MontserratFamily_ResolvesToMontserratFaceWithoutSystemFonts()
    {
        // Arrange: the resolver with the default options
        var resolver = FontChain.CreateResolver(cancellationToken: TestContext.Current.CancellationToken);

        // Act
        var regular = resolver.Resolve("Montserrat", false, false, out var regularFailure);
        var bold = resolver.Resolve("Montserrat, sans-serif", true, false, out var boldFailure);
        var fallback = FontChain.Resolve(FontChain.Load(LiberationFonts.SansRegular), 0x221D);

        // Assert: the faces of the family, no failure, and Noto Sans Math (not Montserrat) still supplies the operator
        Assert.Equal(MontserratFonts.Regular, regular.Face);
        Assert.Equal(MontserratFonts.Bold, bold.Face);
        Assert.Null(regularFailure);
        Assert.Null(boldFailure);
        Assert.Same(FontChain.Load(NotoMathFonts.Math), fallback.Font);
    }

    /// <summary>
    ///     Proves that the default font of each of the 16 design and style combinations is the Liberation face of that
    ///     family and style, and that it is the cached font of the face.
    /// </summary>
    [Theory]
    [MemberData(nameof(DefaultFaceCombinations))]
    public void FontChain_LoadDefault_DesignAndStyle_ReturnsLiberationFaceOfThatFamilyAndStyle(
        bool serif, bool fixedPitch, bool bold, bool italic, string expectedFamily)
    {
        // Act
        var font = FontChain.LoadDefault(serif, fixedPitch, bold, italic);

        // Assert: the family and style of the face it came from, and the style the font itself reports
        Assert.True(FontFaceCache.Shared.TryGetFace(font, out var face));
        Assert.Equal(expectedFamily, face.Family);
        Assert.Equal(bold, face.IsBold);
        Assert.Equal(italic, face.IsItalic);
        Assert.Equal(bold, font.IsBold);
        Assert.Equal(italic, font.IsItalic);
        Assert.Equal(fixedPitch, font.IsFixedPitch);
        Assert.NotEqual(0, font.GetGlyphIndex('A'));
        Assert.Same(font, FontChain.Load(face));
    }

    /// <summary>
    ///     Proves that a null face is rejected by <see cref="FontChain.Load"/> and by
    ///     <see cref="TrueTypeFont.Load(FontFace)"/>.
    /// </summary>
    [Fact]
    public void FontChain_Load_NullFace_ThrowsArgumentNullException()
    {
        // Act / Assert
        Assert.Throws<ArgumentNullException>("face", () => FontChain.Load(null!));
        Assert.Throws<ArgumentNullException>("face", () => TrueTypeFont.Load((FontFace)null!));
    }

    /// <summary>
    ///     Proves that <see cref="TrueTypeFont.Load(FontFace)"/> gives the same parsed font for equal faces, and
    ///     that this is the font that <see cref="FontChain.Load"/> gives.
    /// </summary>
    [Fact]
    public void TrueTypeFont_LoadFontFace_EqualFaces_ReturnSameInstance()
    {
        // Arrange: the Liberation face, and two equal faces made from the same other bytes
        var bytes = LiberationFonts.SansItalic.ReadAllBytes();
        var copy = FontFace.FromBytes(bytes, "copy.ttf");
        var sameCopy = FontFace.FromBytes(bytes, "same-copy.ttf");

        // Act
        var first = TrueTypeFont.Load(LiberationFonts.SansBold);
        var second = TrueTypeFont.Load(LiberationFonts.SansBold);
        var third = TrueTypeFont.Load(copy);
        var fourth = TrueTypeFont.Load(sameCopy);

        // Assert
        Assert.Equal(copy, sameCopy);
        Assert.Same(first, second);
        Assert.Same(first, FontChain.Load(LiberationFonts.SansBold));
        Assert.Same(third, fourth);
        Assert.NotSame(first, third);
        Assert.True(first.IsBold);
        Assert.True(third.IsItalic);
    }

    /// <summary>
    ///     Proves that a face that is replaced by the default face of its weight and style when its data cannot be read
    ///     (an installed file that was removed) keeps the weight and style, and that a readable face is loaded as it is.
    /// </summary>
    [Fact]
    public void FontChain_LoadResolved_UnreadableFace_FallsBackToDefaultOfSameWeightAndStyle()
    {
        // Arrange: a font file whose face is read and which is then removed, so its data can no longer be opened
        var path = System.IO.Path.Join(System.IO.Path.GetTempPath(), $"FontChainTests-{Guid.NewGuid():N}.ttf");
        File.WriteAllBytes(path, LiberationFonts.MonoBoldItalic.ReadAllBytes());
        FontFace face;
        try
        {
            face = FontFace.FromFile(path);
        }
        finally
        {
            File.Delete(path);
        }

        var unreadable = new ResolvedFont(face, "Removed", FontSource.System, Bold: true, Italic: true);
        var readable = new ResolvedFont(LiberationFonts.SerifItalic, "Liberation Serif", FontSource.Bundled, Bold: false, Italic: true);

        // Act
        var fallback = FontChain.LoadResolved(unreadable);
        var loaded = FontChain.LoadResolved(readable);

        // Assert: the default sans face of the same weight and style; the readable face as it is
        Assert.Same(TrueTypeFont.Load(LiberationFonts.SansBoldItalic), fallback);
        Assert.Same(TrueTypeFont.Load(LiberationFonts.SerifItalic), loaded);
        Assert.Throws<ArgumentNullException>("resolved", () => FontChain.LoadResolved(null!));
    }

    /// <summary>
    ///     Proves that an unreadable face is replaced by the default face of the nearest weight, not only of the same bold
    ///     flag: a face of weight 550 (a bold flag of false) is replaced by the bold default (CSS prefers the heavier face
    ///     for a weight above 500 that the family lacks), and a face of weight 300 by the regular one.
    /// </summary>
    [Theory]
    [InlineData(550, true)]
    [InlineData(300, false)]
    [InlineData(800, true)]
    public void FontChain_LoadResolved_UnreadableFaceOfAnyWeight_FallsBackToDefaultOfNearestWeight(int weight, bool expectBold)
    {
        // Arrange: a font file whose face is read, restyled to the weight, and then removed
        var path = System.IO.Path.Join(System.IO.Path.GetTempPath(), $"FontChainTests-{Guid.NewGuid():N}.ttf");
        File.WriteAllBytes(path, LiberationFonts.MonoRegular.ReadAllBytes());
        FontFace face;
        try
        {
            face = FontFace.FromFile(path).WithStyle(weight, false);
        }
        finally
        {
            File.Delete(path);
        }

        var unreadable = new ResolvedFont(face, "Removed", FontSource.System, Bold: false, Italic: false);

        // Act
        var fallback = FontChain.LoadResolved(unreadable);

        // Assert
        Assert.Same(TrueTypeFont.Load(expectBold ? LiberationFonts.SansBold : LiberationFonts.SansRegular), fallback);
    }

    /// <summary>
    ///     Proves that the default font of a weight is the Liberation face of the nearest weight by the CSS Fonts Level 4
    ///     rule: 400 and 700 are the regular and bold faces that the bold flag gives, weights up to 500 give regular, and
    ///     weights from 600 give bold, for every design and for italic.
    /// </summary>
    [Theory]
    [InlineData(1, false)]
    [InlineData(100, false)]
    [InlineData(300, false)]
    [InlineData(400, false)]
    [InlineData(500, false)]
    [InlineData(600, true)]
    [InlineData(700, true)]
    [InlineData(800, true)]
    [InlineData(900, true)]
    [InlineData(1000, true)]
    public void FontChain_LoadDefault_Weight_ReturnsLiberationFaceOfNearestWeight(int weight, bool expectBold)
    {
        foreach (var (serif, fixedPitch) in new[] { (false, false), (true, false), (false, true) })
        {
            foreach (var italic in new[] { false, true })
            {
                // Act
                var font = FontChain.LoadDefault(serif, fixedPitch, weight, italic);

                // Assert: the same cached font as the bold-flag overload gives for that style
                Assert.Same(FontChain.LoadDefault(serif, fixedPitch, expectBold, italic), font);
            }
        }
    }

    /// <summary>
    ///     Proves that the resolver over the standard chain, with its default options, answers a generic family from the
    ///     chain without consulting any installed font.
    /// </summary>
    [Fact]
    public void FontChain_CreateResolver_DefaultOptions_ResolvesGenericFamilyFromChain()
    {
        // Arrange
        var resolver = FontChain.CreateResolver(cancellationToken: TestContext.Current.CancellationToken);

        // Act
        var resolved = resolver.Resolve("monospace", bold: false, italic: true, out var failure);

        // Assert
        Assert.Null(failure);
        Assert.Equal(FontSource.Bundled, resolved.Source);
        Assert.Equal(LiberationFonts.MonoFamily, resolved.Family);
        Assert.Equal(LiberationFonts.MonoItalic, resolved.Face);
        Assert.True(FontChain.LoadResolved(resolved).IsFixedPitch);
    }

    /// <summary>
    ///     Proves that a code point that the primary font covers resolves to the primary font and its glyph.
    /// </summary>
    [Fact]
    public void FontChain_Resolve_PrimaryCoversCodePoint_ReturnsPrimaryAndItsGlyph()
    {
        // Arrange
        var primary = TrueTypeFont.Load(LiberationFonts.SansRegular);

        // Act
        var (font, glyph) = FontChain.Resolve(primary, 'A');

        // Assert
        Assert.Same(primary, font);
        Assert.Equal(primary.GetGlyphIndex('A'), glyph);
        Assert.NotEqual(0, glyph);
    }

    /// <summary>
    ///     Proves that an emoji that only Noto Emoji covers, drawn with a Liberation primary, resolves to Noto Emoji.
    /// </summary>
    [Theory]
    [InlineData(0x1F600)]
    [InlineData(0x1F680)]
    [InlineData(0x2705)]
    public void FontChain_Resolve_LiberationPrimaryAndEmoji_ResolvesToNotoEmoji(int codePoint)
    {
        // Arrange
        var primary = TrueTypeFont.Load(LiberationFonts.SansRegular);
        Assert.Equal(0, primary.GetGlyphIndex(codePoint));

        // Act
        var (font, glyph) = FontChain.Resolve(primary, codePoint);

        // Assert
        Assert.NotSame(primary, font);
        Assert.NotEqual(0, glyph);
        Assert.Equal(font.GetGlyphIndex(codePoint), glyph);
        Assert.Same(TrueTypeFont.Load(NotoEmojiFonts.Regular), font);
    }

    /// <summary>
    ///     Proves that a symbol that only the Noto Sans Symbols fonts (and not Noto Sans, Noto Sans Math or Noto Emoji
    ///     before them) cover resolves through the chain, Noto Sans Symbols before Noto Sans Symbols 2.
    /// </summary>
    [Theory]
    [InlineData(0x2318, "Noto Sans Symbols 2")]
    [InlineData(0x2764, "Noto Sans Symbols 2")]
    [InlineData(0x20E2, "Noto Sans Symbols")]
    public void FontChain_Resolve_LiberationPrimaryAndSymbol_ResolvesThroughSymbolsFonts(int codePoint, string expectedFamily)
    {
        // Arrange
        var primary = TrueTypeFont.Load(LiberationFonts.SansRegular);
        Assert.Equal(0, primary.GetGlyphIndex(codePoint));

        // Act
        var (font, glyph) = FontChain.Resolve(primary, codePoint);

        // Assert
        Assert.NotEqual(0, glyph);
        Assert.Equal(font.GetGlyphIndex(codePoint), glyph);
        Assert.True(FontFaceCache.Shared.TryGetFace(font, out var face));
        Assert.Equal(expectedFamily, face.Family);
    }

    /// <summary>
    ///     Proves that mathematical code points, and scripts that only Noto Sans covers, resolve to the stage of the chain
    ///     that covers them.
    /// </summary>
    [Theory]
    [InlineData(0x221D, "Noto Sans Math")]
    [InlineData(0x1D400, "Noto Sans Math")]
    [InlineData(0x0915, "Noto Sans")]
    [InlineData(0x0370, "Noto Sans")]
    public void FontChain_Resolve_LiberationPrimaryAndMathOrScript_ResolvesToCoveringStage(int codePoint, string expectedFamily)
    {
        // Arrange
        var primary = TrueTypeFont.Load(LiberationFonts.SerifBold);
        Assert.Equal(0, primary.GetGlyphIndex(codePoint));

        // Act
        var (font, glyph) = FontChain.Resolve(primary, codePoint);

        // Assert
        Assert.NotEqual(0, glyph);
        Assert.True(FontFaceCache.Shared.TryGetFace(font, out var face));
        Assert.Equal(expectedFamily, face.Family);
    }

    /// <summary>
    ///     Proves that a code point that nobody covers resolves to the primary font with glyph 0 (its missing-glyph
    ///     box), for a font of the cache and for a font that a caller parsed.
    /// </summary>
    [Theory]
    [InlineData(UncoveredCodePoint)]
    [InlineData(0xE000)]
    [InlineData(0x0E01)]
    public void FontChain_Resolve_CodePointNobodyCovers_ReturnsPrimaryWithGlyphZero(int codePoint)
    {
        // Arrange
        var primary = TrueTypeFont.Load(LiberationFonts.SansRegular);
        var user = NewUserFont();

        // Act
        var fromChain = FontChain.Resolve(primary, codePoint);
        var fromUser = FontChain.Resolve(user, codePoint);

        // Assert
        Assert.Equal((primary, 0), fromChain);
        Assert.Equal((user, 0), fromUser);
    }

    /// <summary>
    ///     Proves that white space and invisible characters never fall back: a primary font that does not map them
    ///     is used with its own glyph (0), even though fonts of the chain cover them.
    /// </summary>
    [Theory]
    [InlineData(0x0020)]
    [InlineData(0x00A0)]
    [InlineData(0x200B)]
    [InlineData(0x200D)]
    [InlineData(0xFE0F)]
    public void FontChain_Resolve_WhitespaceOrIgnorable_NeverFallsBack(int codePoint)
    {
        // Arrange: a font that maps only 'A'
        var primary = NewUserFont();

        // Act
        var (font, glyph) = FontChain.Resolve(primary, codePoint);

        // Assert
        Assert.Same(primary, font);
        Assert.Equal(0, glyph);
    }

    /// <summary>
    ///     Proves that a font that a caller parsed itself takes the style-based candidates of the chain: a sans-serif
    ///     design with its bold, italic, and fixed-pitch flags.
    /// </summary>
    [Theory]
    [InlineData(false, false, false, "Liberation Sans")]
    [InlineData(true, false, false, "Liberation Sans")]
    [InlineData(false, true, false, "Liberation Sans")]
    [InlineData(true, true, false, "Liberation Sans")]
    [InlineData(false, false, true, "Liberation Mono")]
    [InlineData(true, true, true, "Liberation Mono")]
    public void FontChain_Resolve_UserParsedFont_TakesStyleBasedCandidates(bool bold, bool italic, bool fixedPitch, string expectedFamily)
    {
        // Arrange: a font of the caller (it did not come from Load) that maps only 'A', with a style
        var primary = NewUserFont(macStyle: (bold ? 1 : 0) | (italic ? 2 : 0), fixedPitch);
        Assert.False(FontFaceCache.Shared.TryGetFace(primary, out _));
        Assert.Equal((bold, italic, fixedPitch), (primary.IsBold, primary.IsItalic, primary.IsFixedPitch));

        // Act
        var (font, glyph) = FontChain.Resolve(primary, 'B');

        // Assert: the Liberation face of the style of the font
        Assert.NotEqual(0, glyph);
        Assert.True(FontFaceCache.Shared.TryGetFace(font, out var face));
        Assert.Equal(expectedFamily, face.Family);
        Assert.Equal(bold, face.IsBold);
        Assert.Equal(italic, face.IsItalic);
    }

    /// <summary>
    ///     Proves that a font that came from <see cref="TrueTypeFont.Load(FontFace)"/> takes the candidates of its own
    ///     face: the first covering face of the chain's candidate list for it.
    /// </summary>
    [Fact]
    public void FontChain_Resolve_FontOfCache_TakesCandidatesOfItsFace()
    {
        // Arrange: Noto Sans Symbols 2 as the primary, and a character of a script that it lacks
        const int devanagariKa = 0x0915;
        var primary = TrueTypeFont.Load(NotoSymbolsFonts.Symbols2);
        Assert.Equal(0, primary.GetGlyphIndex(devanagariKa));
        var expected = FontChain.Standard.GetCandidates(NotoSymbolsFonts.Symbols2).First(face => face.Covers(devanagariKa));

        // Act
        var (font, glyph) = FontChain.Resolve(primary, devanagariKa);

        // Assert
        Assert.NotEqual(0, glyph);
        Assert.True(FontFaceCache.Shared.TryGetFace(font, out var face));
        Assert.Equal(expected, face);
        Assert.NotSame(primary, font);
    }

    /// <summary>
    ///     Proves that an explicit chain is used instead of the standard chain.
    /// </summary>
    [Fact]
    public void FontChain_Resolve_ExplicitChain_UsesThatChain()
    {
        // Arrange
        var primary = TrueTypeFont.Load(LiberationFonts.SansRegular);

        // Act
        var withEmptyChain = FontChain.Resolve(primary, 0x1F600, FontFallbackChain.Empty);
        var withStandardChain = FontChain.Resolve(primary, 0x1F600, FontChain.Standard);

        // Assert
        Assert.Equal((primary, 0), withEmptyChain);
        Assert.NotSame(primary, withStandardChain.Font);
        Assert.NotEqual(0, withStandardChain.GlyphIndex);
    }

    /// <summary>
    ///     Proves that a null primary font or a null chain is rejected.
    /// </summary>
    [Fact]
    public void FontChain_Resolve_NullArguments_ThrowArgumentNullException()
    {
        // Arrange
        var primary = TrueTypeFont.Load(LiberationFonts.SansRegular);

        // Act / Assert
        Assert.Throws<ArgumentNullException>("primary", () => FontChain.Resolve(null!, 'A'));
        Assert.Throws<ArgumentNullException>("chain", () => FontChain.Resolve(primary, 'A', null!));
        Assert.Throws<ArgumentNullException>("primary", () => FontChain.FindMissing(null!, "A"));
        Assert.Throws<ArgumentNullException>("text", () => FontChain.FindMissing(primary, null!));
    }

    /// <summary>
    ///     Proves that text that the primary font and the chain cover has no missing characters, and that the characters
    ///     that nobody covers are listed once each, ascending, while invisible characters are never listed.
    /// </summary>
    [Fact]
    public void FontChain_FindMissing_TextWithUncoveredCharacters_ListsDistinctAscendingCodePoints()
    {
        // Arrange
        var primary = TrueTypeFont.Load(LiberationFonts.SansRegular);
        const string covered = "Hello \u221D \u2318 \U0001F600 \u0915";

        // Act
        var none = FontChain.FindMissing(primary, covered);
        var missing = FontChain.FindMissing(primary, covered + "\uE001\U0010FFFD\uE001\uE000");
        var invisible = FontChain.FindMissing(NewUserFont(), "A\u200D\uFE0F \u200B");

        // Assert
        Assert.Empty(none);
        Assert.Equal(new[] { 0xE000, 0xE001, UncoveredCodePoint }, missing);
        Assert.Empty(invisible);
        Assert.Empty(FontChain.FindMissing(primary, string.Empty));
    }

    /// <summary>
    ///     Builds a font that a caller parsed itself (it did not come from the cache): a TrueType font that maps only
    ///     'A', with a style.
    /// </summary>
    /// <param name="macStyle">The <c>head.macStyle</c> bits: 1 bold, 2 italic.</param>
    /// <param name="fixedPitch">Whether the font has a <c>post</c> table that says it is monospaced.</param>
    /// <returns>The font.</returns>
    private static TrueTypeFont NewUserFont(int macStyle = 0, bool fixedPitch = false)
    {
        var notdef = SyntheticFontBuilder.SimpleGlyph();
        var glyphA = SyntheticFontBuilder.SimpleGlyph([(0, 0, true), (500, 0, true), (250, 800, true)]);
        var builder = new SyntheticFontBuilder()
            .AddTable("head", SyntheticFontBuilder.Head(1000, 0, macStyle))
            .AddTable("maxp", SyntheticFontBuilder.Maxp(2))
            .AddTable("hhea", SyntheticFontBuilder.Hhea(800, -200, 50, 2))
            .AddTable("hmtx", SyntheticFontBuilder.Hmtx([0, 500]))
            .AddTable("loca", SyntheticFontBuilder.Loca([notdef.Length, glyphA.Length], longFormat: false))
            .AddTable("glyf", [.. notdef, .. glyphA])
            .AddTable("cmap", SyntheticFontBuilder.CmapFormat4(3, 1, [(65, 1)]));
        if (fixedPitch)
        {
            builder.AddTable("post", SyntheticFontBuilder.Post(1));
        }

        using var stream = new MemoryStream(builder.Build());
        return TrueTypeFont.Load(stream);
    }
}
