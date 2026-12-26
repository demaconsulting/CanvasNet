using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Fonts;
using DemaConsulting.CanvasNet.Rendering;
using DemaConsulting.CanvasNet.VegaLite.Guides;
using DemaConsulting.CanvasNet.VegaLite.Scenegraph;
using DemaConsulting.Fonts;
using DemaConsulting.Fonts.Montserrat;
using DemaConsulting.Fonts.NotoSans;

namespace DemaConsulting.CanvasNet.VegaLite.Tests.Guides;

/// <summary>
///     Tests of font resolution and text measurement.
/// </summary>
public class TextMeasurerTests
{
    /// <summary>The code points that no font of the standard chain covers, among those of the text with the private-use characters.</summary>
    private static readonly int[] MissingCodePoints = [0x4E2D, 0xE000];

    /// <summary>The code point that the text without a limit is missing.</summary>
    private static readonly int[] MissingPrivateUse = [0xE000];

    /// <summary>The code point that the ellipsis is missing.</summary>
    private static readonly int[] MissingEllipsisCodePoint = [0xE001];
    /// <summary>
    ///     Validates that a character the font lacks but a bundled fallback font covers is measured with the
    ///     fallback advance and is not reported missing, while a character no bundled font covers is reported.
    /// </summary>
    [Fact]
    public void TextMeasurer_FindMissingGlyphs_AndMeasureWidth_UseTheBundledFallbackChain()
    {
        // Arrange
        var measurer = new TextMeasurer();
        var font = new TextFont(null, 20);
        var sans = measurer.ResolveFont(font);
        var covered = new SceneText("mark-text", 0, 0, ["a \u221D b \u226B c"]);
        var uncovered = new SceneText("mark-text", 0, 0, ["a \uE000", "\u4E2D \uE000"]) { FontSize = 20 };

        // Act
        var width = measurer.MeasureWidth("\u221D", font);
        var missingCovered = measurer.FindMissingGlyphs(covered);
        var missingUncovered = measurer.FindMissingGlyphs(uncovered);

        // Assert: the proportional-to sign has a real advance, not the missing-glyph box's one
        Assert.True(width > 0);
        Assert.NotEqual(TextRenderer.MeasureText("\uE000", sans, 20).Width, width);
        Assert.Empty(missingCovered);
        Assert.Equal(MissingCodePoints, missingUncovered);
        Assert.Empty(measurer.FindMissingGlyphs(new SceneText("mark-text", 0, 0, [])));
    }

    /// <summary>
    ///     Validates that only the text that is drawn is checked: a missing character that the truncation at the
    ///     limit cuts off is not reported, one within the limit is, and a missing ellipsis is (it is drawn).
    /// </summary>
    [Fact]
    public void TextMeasurer_FindMissingGlyphs_ChecksOnlyTheTruncatedTextThatIsDrawn()
    {
        // Arrange
        var measurer = new TextMeasurer();
        var font = new TextFont(null, 20);
        const double limit = 60;
        var cutOff = new string('a', 26) + "\uE000";
        var within = "a\uE000" + new string('b', 25);
        var truncated = new SceneText("mark-text", 0, 0, [cutOff]) { FontSize = 20, Limit = limit };
        var unlimited = new SceneText("mark-text", 0, 0, [cutOff]) { FontSize = 20 };
        var inside = new SceneText("mark-text", 0, 0, [within]) { FontSize = 20, Limit = limit };
        var ellipsis = new SceneText("mark-text", 0, 0, [cutOff]) { FontSize = 20, Limit = limit, Ellipsis = "\uE001" };

        // Act
        var drawn = measurer.TextValue(cutOff, font, limit);
        var missingTruncated = measurer.FindMissingGlyphs(truncated);
        var missingUnlimited = measurer.FindMissingGlyphs(unlimited);
        var missingInside = measurer.FindMissingGlyphs(inside);
        var missingEllipsis = measurer.FindMissingGlyphs(ellipsis);

        // Assert: the limit really truncates, so the cut-off character is not drawn and not reported
        Assert.True(drawn.Length < cutOff.Length);
        Assert.DoesNotContain('\uE000', drawn);
        Assert.Empty(missingTruncated);
        Assert.Equal(MissingPrivateUse, missingUnlimited);
        Assert.Equal(MissingPrivateUse, missingInside);
        Assert.Equal(MissingEllipsisCodePoint, missingEllipsis);
    }

    /// <summary>
    ///     Validates that every default and generic family resolves to the bundled Liberation fonts, whatever is installed.
    /// </summary>
    [Fact]
    public void TextMeasurer_Resolve_DefaultUsesBundledFonts()
    {
        // Arrange: the bundled fonts, and families that must map to each of them
        var sans = FontChain.LoadDefault(serif: false, fixedPitch: false, bold: false, italic: false);
        var serif = FontChain.LoadDefault(serif: true, fixedPitch: false, bold: false, italic: false);
        var mono = FontChain.LoadDefault(serif: false, fixedPitch: true, bold: false, italic: false);
        string?[] sansFamilies =
        [
            null, string.Empty, "  ", "sans-serif", "system-ui", "Helvetica", "Arial", "Helvetica Neue", "Verdana", "ARIAL",
            "\"Helvetica Neue\", Arial, sans-serif", "'Segoe UI', sans-serif", "No Such Family 7", "No Such Family 7, Other Family",
        ];
        string[] serifFamilies = ["serif", "Times", "Times New Roman", "Georgia", "'Times New Roman', serif", "No Such Family, serif"];
        string[] monoFamilies = ["monospace", "Courier", "Courier New", "Menlo", "Consolas", "ui-monospace, monospace"];

        // Act
        var measurers = new[] { new TextMeasurer(), new TextMeasurer(new VegaLiteFontOptions { UseSystemFonts = true }) };

        // Assert: both measurers (system fonts off and on) use the very same bundled font objects for generic families
        foreach (var measurer in measurers)
        {
            foreach (var resolved in sansFamilies.Select(family => measurer.Resolve(family, null, null)))
            {
                Assert.Equal(FontSource.Bundled, resolved.Source);
                Assert.Equal("Liberation Sans", resolved.Family);
                Assert.Same(sans, FontChain.LoadResolved(resolved));
            }

            foreach (var resolved in serifFamilies.Select(family => measurer.Resolve(family, null, null)))
            {
                Assert.Equal((FontSource.Bundled, "Liberation Serif"), (resolved.Source, resolved.Family));
                Assert.Same(serif, FontChain.LoadResolved(resolved));
            }

            foreach (var resolved in monoFamilies.Select(family => measurer.Resolve(family, null, null)))
            {
                Assert.Equal((FontSource.Bundled, "Liberation Mono"), (resolved.Source, resolved.Family));
                Assert.Same(mono, FontChain.LoadResolved(resolved));
            }
        }
    }

    /// <summary>
    ///     Validates the weight and style rules: a weight above 500 or bold selects the bold face of Liberation (which has
    ///     Regular and Bold; the weights from 501 to 599 selected Regular before the weight was used), 500 and below the
    ///     regular face, and italic and oblique the italic face.
    /// </summary>
    [Fact]
    public void TextMeasurer_Resolve_WeightAndStyleSelectTheFace()
    {
        // Arrange
        var measurer = new TextMeasurer();

        // Act
        var regular = measurer.Resolve("sans-serif", "normal", "normal");
        var bold = measurer.Resolve("sans-serif", "bold", null);
        var heavy = measurer.Resolve("sans-serif", "700", null);
        var semi = measurer.Resolve("sans-serif", "600", null);
        var medium = measurer.Resolve("sans-serif", "500", null);
        var aboveMedium = measurer.Resolve("sans-serif", "599", null);
        var italic = measurer.Resolve("sans-serif", null, "italic");
        var oblique = measurer.Resolve("sans-serif", null, "oblique");
        var boldItalicSerif = measurer.Resolve("serif", "bold", "italic");

        // Assert
        Assert.Same(FontChain.LoadDefault(false, false, false, false), FontChain.LoadResolved(regular));
        Assert.Same(FontChain.LoadDefault(false, false, true, false), FontChain.LoadResolved(bold));
        Assert.Same(FontChain.LoadResolved(bold), FontChain.LoadResolved(heavy));
        Assert.Same(FontChain.LoadResolved(bold), FontChain.LoadResolved(semi));
        Assert.Same(FontChain.LoadResolved(regular), FontChain.LoadResolved(medium));
        Assert.Same(FontChain.LoadResolved(bold), FontChain.LoadResolved(aboveMedium));
        Assert.Same(FontChain.LoadDefault(false, false, false, true), FontChain.LoadResolved(italic));
        Assert.Same(FontChain.LoadResolved(italic), FontChain.LoadResolved(oblique));
        Assert.Same(FontChain.LoadDefault(true, false, true, true), FontChain.LoadResolved(boldItalicSerif));
        Assert.Equal((true, true), (boldItalicSerif.Bold, boldItalicSerif.Italic));
        Assert.True(TextMeasurer.IsBold("bolder"));
        Assert.False(TextMeasurer.IsBold("lighter"));
        Assert.False(TextMeasurer.IsBold(null));
        Assert.False(TextMeasurer.IsItalic("normal"));
        Assert.Same(regular, measurer.Resolve("sans-serif", "normal", "normal"));
    }

    /// <summary>
    ///     Validates the reading of a weight as a CSS number: the keywords, numbers (the fraction dropped and the range
    ///     kept), and a weight that is missing or cannot be read.
    /// </summary>
    /// <param name="weight">The weight.</param>
    /// <param name="expected">The CSS number.</param>
    [Theory]
    [InlineData(null, 400)]
    [InlineData("", 400)]
    [InlineData("  ", 400)]
    [InlineData("normal", 400)]
    [InlineData("NORMAL", 400)]
    [InlineData("bold", 700)]
    [InlineData(" Bold ", 700)]
    [InlineData("bolder", 700)]
    [InlineData("lighter", 100)]
    [InlineData("300", 300)]
    [InlineData("800", 800)]
    [InlineData("300.9", 300)]
    [InlineData("1e2", 100)]
    [InlineData("1", 1)]
    [InlineData("0", 1)]
    [InlineData("-5", 1)]
    [InlineData("1000", 1000)]
    [InlineData("1001", 1000)]
    [InlineData("1e9", 1000)]
    [InlineData("1e309", 1000)]
    [InlineData("Infinity", 1000)]
    [InlineData("-Infinity", 1)]
    [InlineData("NaN", 400)]
    [InlineData("heavy", 400)]
    [InlineData("12px", 400)]
    public void TextMeasurer_ParseWeight_ReadsKeywordsAndNumbersAsCssWeights(string? weight, int expected)
    {
        // Act and assert
        Assert.Equal(expected, TextMeasurer.ParseWeight(weight));
    }

    /// <summary>
    ///     Validates that a family with more than two weights (Montserrat, which the standard chain holds) resolves to the face
    ///     of the weight, whether the weight is a number or a keyword, and to the nearest weight when it has none, and that
    ///     <c>bolder</c> and <c>lighter</c> are relative to the initial weight.
    /// </summary>
    /// <param name="weight">The weight.</param>
    /// <param name="face">The Montserrat face (<c>Light</c>, <c>Regular</c>, <c>Bold</c>, or <c>ExtraBold</c>).</param>
    [Theory]
    [InlineData("300", "Light")]
    [InlineData("100", "Light")]
    [InlineData("lighter", "Light")]
    [InlineData("400", "Regular")]
    [InlineData("normal", "Regular")]
    [InlineData(null, "Regular")]
    [InlineData("500", "Regular")]
    [InlineData("600", "Bold")]
    [InlineData("700", "Bold")]
    [InlineData("bold", "Bold")]
    [InlineData("bolder", "Bold")]
    [InlineData("800", "ExtraBold")]
    [InlineData("900", "ExtraBold")]
    public void TextMeasurer_Resolve_MontserratWeight_SelectsTheFaceOfThatWeight(string? weight, string face)
    {
        // Arrange: no installed font is consulted by default
        var measurer = new TextMeasurer();
        var expected = face switch
        {
            "Light" => MontserratFonts.Light,
            "Regular" => MontserratFonts.Regular,
            "Bold" => MontserratFonts.Bold,
            _ => MontserratFonts.ExtraBold,
        };

        // Act
        var resolved = measurer.Resolve("Montserrat, sans-serif", weight, null);

        // Assert
        Assert.Equal(expected, resolved.Face);
        Assert.Same(FontChain.Load(expected), measurer.ResolveFont(new TextFont("Montserrat", 11, weight, null)));
    }

    /// <summary>
    ///     Validates that the weights 400 and 700 resolve to the same faces as before the weight was used, for every design and
    ///     style of Liberation, and that Montserrat italic takes the italic face of the nearest weight.
    /// </summary>
    [Fact]
    public void TextMeasurer_Resolve_RegularAndBold_AreUnchangedAndItalicTakesNearestWeight()
    {
        // Arrange
        var measurer = new TextMeasurer();

        // Act and assert: 400 and 700 are the faces of the flags, upright and italic, for the three designs
        foreach (var family in new[] { "sans-serif", "serif", "monospace" })
        {
            foreach (var italic in new[] { null, "italic" })
            {
                var isItalic = italic is not null;
                Assert.Equal(measurer.Resolve(family, null, italic).Face, measurer.Resolve(family, "400", italic).Face);
                Assert.Equal(measurer.Resolve(family, "bold", italic).Face, measurer.Resolve(family, "700", italic).Face);
                Assert.Equal(isItalic, measurer.Resolve(family, "400", italic).Italic);
                Assert.True(measurer.Resolve(family, "700", italic).Bold);
                Assert.False(measurer.Resolve(family, "400", italic).Bold);
            }
        }

        // Act and assert: Montserrat italic has 400 and 700 only
        Assert.Equal(MontserratFonts.Italic, measurer.Resolve("Montserrat", "300", "italic").Face);
        Assert.Equal(MontserratFonts.BoldItalic, measurer.Resolve("Montserrat", "800", "italic").Face);
    }

    /// <summary>
    ///     Validates that a named family that is not generic is ignored unless system fonts or directories are enabled.
    /// </summary>
    [Fact]
    public void TextMeasurer_Resolve_NamedFamilyNeedsSystemFontsOrDirectories()
    {
        // Arrange: a family that is installed on this machine, if any. The families the measurer maps itself are excluded (it
        // owns that list, which also holds names such as "Helvetica Neue" that macOS installs), as are names that a CSS family
        // list cannot carry unchanged and faces that cannot be loaded as fonts (the host may install formats the loader rejects).
        var installed = SystemFontCatalog.Faces.FirstOrDefault(f =>
            !string.IsNullOrWhiteSpace(f.Family)
            && !TextMeasurer.IsMappedFamily(f.Family)
            && GenericFontFamilies.SplitFamilyList(f.Family).SequenceEqual([f.Family])
            && CanLoad(f));
        var bundledSans = FontChain.LoadDefault(false, false, false, false);

        // Act / Assert: without options, a family that does not exist resolves to the sans-serif font of the standard chain
        Assert.Same(bundledSans, new TextMeasurer().ResolveFont("Surely Not Installed Family", null, null));
        Assert.Same(bundledSans, new TextMeasurer(new VegaLiteFontOptions { UseSystemFonts = true }).ResolveFont("Surely Not Installed Family", null, null));

        if (installed is null)
        {
            Assert.Skip("No font that the measurer does not map itself is installed on this machine.");
        }

        // Assert: the installed family is ignored by default and by an explicit UseSystemFonts = false
        var ignored = new TextMeasurer(new VegaLiteFontOptions { UseSystemFonts = false }).Resolve(installed.Family, null, null);
        Assert.Equal(FontSource.Bundled, ignored.Source);
        Assert.Same(bundledSans, FontChain.LoadResolved(ignored));
        Assert.Same(bundledSans, new TextMeasurer().ResolveFont(installed.Family, null, null));

        // Assert: with UseSystemFonts the same family is loaded from the host (case-insensitive), and a missing first family falls through
        var installedFamily = installed.Family;
        var used = new TextMeasurer(new VegaLiteFontOptions { UseSystemFonts = true }).Resolve(installedFamily.ToUpperInvariant(), null, null);
        var fallthrough = new TextMeasurer(new VegaLiteFontOptions { UseSystemFonts = true }).Resolve("Surely Not Installed, '" + installedFamily + "'", null, null);
        Assert.Equal(FontSource.System, used.Source);
        Assert.Equal(installedFamily, used.Family, ignoreCase: true);
        Assert.Equal(FontSource.System, fallthrough.Source);
    }

    /// <summary>
    ///     Validates fonts found in additional directories: by family name, ignoring unusable files and missing folders.
    /// </summary>
    [Fact]
    public void TextMeasurer_Resolve_AdditionalDirectoryFontIsFoundByFamilyName()
    {
        // Arrange: the Noto Sans font file in a temporary directory (a family that no generic name maps to), next to a file that
        // is not a font
        var folder = Path.Join(Path.GetTempPath(), "vegalite-fonts-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            File.WriteAllBytes(Path.Join(folder, "NotoSans-Regular.ttf"), NotoSansFonts.Regular.ReadAllBytes());
            File.WriteAllText(Path.Join(folder, "broken.ttf"), "this is not a font");
            File.WriteAllText(Path.Join(folder, "notes.txt"), "ignored");
            var family = NotoSansFonts.Regular.Family;
            Assert.NotNull(family);
            var options = new VegaLiteFontOptions { AdditionalDirectories = [Path.Join(folder, "missing"), folder] };
            var bundledSans = FontChain.LoadDefault(false, false, false, false);

            // Act
            var measurer = new TextMeasurer(options);
            var found = measurer.Resolve(family, null, null);
            var upper = measurer.Resolve(family.ToUpperInvariant(), "bold", null);
            var listed = measurer.Resolve("Missing One, \"" + family + "\", serif", null, null);
            var generic = measurer.Resolve("serif", null, null);
            var without = new TextMeasurer().Resolve(family, null, null);

            // Assert: found by name (case-insensitive), a face without the requested style is used as it is
            Assert.Equal(FontSource.AdditionalDirectory, found.Source);
            Assert.Equal(family, found.Family);
            Assert.Equal(FontSource.AdditionalDirectory, upper.Source);
            Assert.Equal(FontSource.AdditionalDirectory, listed.Source);

            // Assert: generic families never come from the directories, and without the option the family is the one of the
            // standard chain (it has the real Noto Sans), not the fallback sans-serif font
            Assert.Equal(FontSource.Bundled, generic.Source);
            Assert.Equal((FontSource.Bundled, family), (without.Source, without.Family));
            Assert.Same(FontChain.Load(NotoSansFonts.Regular), FontChain.LoadResolved(without));
            Assert.NotSame(bundledSans, FontChain.LoadResolved(without));

            // Assert: the directory font measures differently from the fallback, so the option really changes the layout
            var text = "Quarterly report";
            Assert.NotEqual(
                TextRenderer.MeasureText(text, bundledSans, 20).Width,
                measurer.MeasureWidth(text, new TextFont(family, 20)),
                3);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>
    ///     Validates that the additional directories are scanned by the scanner of DemaConsulting.Fonts: recursively, to any depth (the
    ///     earlier scan stopped at a depth of 4), and with the files that are not fonts ignored.
    /// </summary>
    [Fact]
    public void TextMeasurer_Resolve_AdditionalDirectoryScanIsRecursive()
    {
        // Arrange: a font file seven directories deep, next to a file that is not a font
        var folder = Path.Join(Path.GetTempPath(), "vegalite-deep-" + Guid.NewGuid().ToString("N"));
        var deep = Path.Join(folder, "a", "b", "c", "d", "e", "f", "g");
        Directory.CreateDirectory(deep);
        try
        {
            File.WriteAllBytes(Path.Join(deep, "NotoSans-Regular.ttf"), NotoSansFonts.Regular.ReadAllBytes());
            File.WriteAllText(Path.Join(deep, "notes.txt"), "ignored");
            var family = NotoSansFonts.Regular.Family;
            Assert.NotNull(family);

            // Act
            var found = new TextMeasurer(new VegaLiteFontOptions { AdditionalDirectories = [folder] }).Resolve(family, null, null);

            // Assert
            Assert.Equal(FontSource.AdditionalDirectory, found.Source);
            Assert.Equal(family, found.Family);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>
    ///     Determines whether a face of an installed font file can be loaded.
    /// </summary>
    /// <param name="face">The face.</param>
    /// <returns>True when the face loads.</returns>
    private static bool CanLoad(FontFace face)
    {
        try
        {
            return FontChain.Load(face) is not null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException
            or NotSupportedException or OverflowException or FormatException or InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>
    ///     Validates widths, line splitting, truncation with the ellipsis and the extent of line blocks.
    /// </summary>
    [Fact]
    public void TextMeasurer_Measure_TruncatesAndSplitsLines()
    {
        // Arrange
        var measurer = new TextMeasurer();
        var sans = new TextFont("sans-serif", 10);
        var bundled = FontChain.LoadDefault(false, false, false, false);

        // Act / Assert: lines split at line feeds, carriage returns and both
        Assert.Equal(["a", "b", "c", "d"], TextMeasurer.SplitLines("a\nb\r\nc\rd"));
        Assert.Equal(["", ""], TextMeasurer.SplitLines("\n"));
        Assert.Empty(TextMeasurer.SplitLines(null));
        Assert.Empty(TextMeasurer.SplitLines(string.Empty));

        // Assert: the width is the advance width of the bundled font at the size, and scales linearly with it
        var width = measurer.MeasureWidth("Hello, world", sans);
        Assert.Equal(TextRenderer.MeasureText("Hello, world", bundled, 10).Width, width, 4);
        Assert.Equal(2 * width, measurer.MeasureWidth("Hello, world", sans with { Size = 20 }), 3);
        Assert.Equal(0, measurer.MeasureWidth(string.Empty, sans));
        Assert.Equal(0, measurer.MeasureWidth("x", sans with { Size = 0 }));
        Assert.True(measurer.MeasureWidth("Hello", sans with { Weight = "bold" }) > measurer.MeasureWidth("Hello", sans));
        Assert.Equal(measurer.MeasureWidth("iiii", new TextFont("monospace", 10)), measurer.MeasureWidth("WWWW", new TextFont("monospace", 10)), 4);

        // Arrange: a limit that a long line does not fit in
        var text = "The quick brown fox jumps over the lazy dog";
        var limit = 100.0;

        // Act
        var cut = measurer.Truncate(text, sans, limit);
        var longer = text[..(cut.Length)] + "\u2026";

        // Assert: Vega's rule: the result ends with the ellipsis, is narrower than the limit, and one more character would not fit
        Assert.EndsWith("\u2026", cut, StringComparison.Ordinal);
        Assert.StartsWith(cut[..^1], text, StringComparison.Ordinal);
        Assert.True(cut.Length < text.Length);
        Assert.True(measurer.MeasureWidth(cut, sans) < limit);
        Assert.True(measurer.MeasureWidth(longer, sans) >= limit);

        // Assert: a text that fits is unchanged, a tiny limit leaves only the ellipsis, and cutting at the start keeps the end
        Assert.Equal("short", measurer.Truncate("short", sans, 100));
        Assert.Equal("\u2026", measurer.Truncate(text, sans, 1));
        Assert.Equal("...", measurer.Truncate("abcdefghij", sans, 12, "...")[^3..]);
        var cutAtStart = measurer.Truncate(text, sans, limit, null, rightToLeft: true);
        Assert.StartsWith("\u2026", cutAtStart, StringComparison.Ordinal);
        Assert.EndsWith(cutAtStart[1..], text, StringComparison.Ordinal);
        Assert.True(measurer.MeasureWidth(cutAtStart, sans) <= limit);

        // Assert: the drawn text is trimmed, truncated only when a limit is set
        Assert.Equal("padded", measurer.TextValue("  padded \t", sans));
        Assert.Equal(string.Empty, measurer.TextValue(null, sans, 50));
        Assert.Equal(cut, measurer.TextValue(text, sans, limit));
        Assert.Equal(text, measurer.TextValue(text, sans, 0));

        // Assert: three lines of a 10 pixel font are 10 + 2 * 12 = 34 high (line height defaults to size + 2), 50 with 20
        var block = measurer.Measure(["one", "a longer second line", "3"], sans);
        Assert.Equal(34, block.Height);
        Assert.Equal(12, block.LineHeight);
        Assert.Equal(measurer.MeasureWidth("a longer second line", sans), block.Width, 6);
        Assert.Equal(50, measurer.Measure(["one", "two", "three"], sans, lineHeight: 20).Height);
        Assert.Equal(10, measurer.Measure(["one"], sans).Height);
        Assert.Equal(10, measurer.Measure([], sans).Height);
        Assert.Equal(0, measurer.Measure([], sans).Width);

        // Assert: truncation is part of the measurement: the widest line is the limited one
        var limited = measurer.Measure([text, "tiny"], sans, limit: limit);
        Assert.Equal(cut, limited.Lines[0]);
        Assert.Equal(measurer.MeasureWidth(cut, sans), limited.Width, 6);
        Assert.True(limited.Width < limit);
    }

    /// <summary>
    ///     Validates Vega's baseline offsets (rounded half up, as JavaScript does), the line height and the family list parser.
    /// </summary>
    [Fact]
    public void TextMeasurer_BaselineOffset_FollowsVegaConstants()
    {
        // Act / Assert: 10 pixel font: top 7.9, middle 3, bottom -2.1, line-top 2.9 + 6, line-bottom 2.9 - 6
        Assert.Equal(8, TextMeasurer.BaselineOffset("top", 10));
        Assert.Equal(3, TextMeasurer.BaselineOffset("middle", 10));
        Assert.Equal(-2, TextMeasurer.BaselineOffset("bottom", 10));
        Assert.Equal(9, TextMeasurer.BaselineOffset("line-top", 10));
        Assert.Equal(-3, TextMeasurer.BaselineOffset("line-bottom", 10));
        Assert.Equal(0, TextMeasurer.BaselineOffset("alphabetic", 10));
        Assert.Equal(0, TextMeasurer.BaselineOffset(null, 10));

        // Assert: a 13 pixel font (the title): 10.27, 3.9 and -2.73
        Assert.Equal(10, TextMeasurer.BaselineOffset("top", 13));
        Assert.Equal(4, TextMeasurer.BaselineOffset("middle", 13));
        Assert.Equal(-3, TextMeasurer.BaselineOffset("bottom", 13));

        // Assert: an explicit line height changes the line-based baselines: 2.9 + 10 and 2.9 - 10
        Assert.Equal(13, TextMeasurer.BaselineOffset("line-top", 10, 20));
        Assert.Equal(-7, TextMeasurer.BaselineOffset("line-bottom", 10, 20));

        // Assert: halves round up like JavaScript's Math.round: 0.3 * 50 is not a half, but -0.21 * 50 = -10.5 gives -10
        Assert.Equal(-10, TextMeasurer.BaselineOffset("bottom", 50));
        Assert.Equal(-10, TextMeasurer.RoundHalfUp(-10.5));
        Assert.Equal(3, TextMeasurer.RoundHalfUp(2.5));
        Assert.Equal(12, TextMeasurer.LineHeight(10));
        Assert.Equal(15, TextMeasurer.LineHeight(10, 15));
    }

    /// <summary>
    ///     Validates the bounds of text the way Vega computes them, including rotation.
    /// </summary>
    [Fact]
    public void TextMeasurer_GetBounds_FollowsVegaTextBounds()
    {
        // Arrange
        var measurer = new TextMeasurer();
        var font = new TextFont("sans-serif", 13, "bold");
        var width = measurer.MeasureWidth("Title", font);

        // Act
        var left = measurer.GetBounds(new SceneText("t", 10, 20, ["Title"]) { FontSize = 13, FontWeight = "bold", Baseline = "top" });
        var centered = measurer.GetBounds(new SceneText("t", 0, 0, ["Title"]) { FontSize = 13, FontWeight = "bold", Baseline = "top", Align = "center" });
        var rotated = measurer.GetBounds(new SceneText("t", 0, 0, ["Title"]) { FontSize = 13, FontWeight = "bold", Baseline = "top", Align = "center", Angle = -90 });
        var multi = measurer.GetBounds(new SceneText("t", 0, 0, ["a", "b", "c"]) { FontSize = 10, Baseline = "top" });
        var alphabetic = measurer.GetBounds(new SceneText("t", 0, 0, ["a"]) { FontSize = 10 });

        // Assert: the box starts at the anchor and is as wide as the text and as high as the font (the baseline offset 10 minus 80% = 10)
        Assert.Equal(10, left.X1, 6);
        Assert.Equal(20, left.Y1, 6);
        Assert.Equal(10 + width, left.X2, 4);
        Assert.Equal(33, left.Y2, 6);

        // Assert: centering moves the box by half its width; rotating by -90 degrees turns width into height
        Assert.Equal(-width / 2, centered.X1, 4);
        Assert.Equal(width / 2, centered.X2, 4);
        Assert.Equal((0.0, 13.0), (rotated.X1, rotated.X2));
        Assert.Equal(-width / 2, rotated.Y1, 4);
        Assert.Equal(width / 2, rotated.Y2, 4);

        // Assert: three lines are 10 + 2 * 12 high; an alphabetic baseline sits at the box's 80% line (the box starts 8 above it)
        Assert.Equal(34, multi.Height, 6);
        Assert.Equal(-8, alphabetic.Y1, 6);
        Assert.Equal(2, alphabetic.Y2, 6);
    }

    /// <summary>
    ///     Validates that a font size that is finite as a double but not usable as a single (it overflows to infinity or underflows to zero) is unmeasurable instead of throwing
    ///     the raw exception of the core text renderer, for the width, the metrics, the truncation and the bounds of a text.
    /// </summary>
    [Fact]
    public void TextMeasurer_UnrepresentableFontSizeIsUnmeasurableAndNeverThrows()
    {
        // Arrange: 1e300 is finite as a double and infinity as a single; 1e-300 is a positive double and zero as a single; the others are not usable at all
        var measurer = new TextMeasurer();
        var sizes = new[] { 1e300, 1e39, double.MaxValue, 1e-300, 1e-46, 0, -5, double.NaN, double.PositiveInfinity };

        foreach (var size in sizes)
        {
            var font = new TextFont("sans-serif", size);

            // Act / Assert: no width and no metrics, and a limit cannot make the truncation throw (a text of zero width is below any positive limit and is returned whole)
            Assert.Equal(0, measurer.MeasureWidth("Hello", font));
            Assert.Equal(new FontMetrics(0, 0), measurer.GetMetrics(font));
            Assert.Equal("Hello", measurer.Truncate("Hello", font, 10));
            Assert.Equal("Hello", measurer.TextValue("  Hello ", font, 10));
            Assert.Equal(0, measurer.Measure(["Hello"], font, 10).Width);

            // Assert: the height, the line height and the bounds are zero too, never huge or non-finite, with one line or several
            var extent = measurer.Measure(["Hello", "World"], font, lineHeight: 5);
            Assert.Equal((0.0, 0.0, 0.0), (extent.Width, extent.Height, extent.LineHeight));
            Assert.Equal(2, extent.Lines.Count);
            var unmeasured = measurer.GetBounds(new SceneText("t", 7, 9, ["Hello", "World"]) { FontSize = size, Limit = 50, Baseline = "top", Align = "center", Angle = 30 });
            Assert.Equal((7.0, 9.0, 7.0, 9.0), (unmeasured.X1, unmeasured.Y1, unmeasured.X2, unmeasured.Y2));
        }

        // Assert: float.MaxValue * 2 is a finite double that is infinity as a single
        var twiceMax = new TextFont("sans-serif", (double)float.MaxValue * 2);
        Assert.Equal(0, measurer.Measure(["Hello"], twiceMax).Height);
        Assert.Equal(0, measurer.GetBounds(new SceneText("t", 0, 0, ["Hello"]) { FontSize = twiceMax.Size }).Height);

        // Assert: a huge but representable size is still measured, and every output stays finite
        var huge = measurer.Measure(["Hi", "There"], new TextFont("sans-serif", 1e38));
        Assert.All([huge.Width, huge.Height, huge.LineHeight], value => Assert.True(double.IsFinite(value) && value > 0));
        var hugeBounds = measurer.GetBounds(new SceneText("t", 0, 0, ["Hi"]) { FontSize = 1e38, Baseline = "top" });
        Assert.All([hugeBounds.X1, hugeBounds.Y1, hugeBounds.X2, hugeBounds.Y2], value => Assert.True(double.IsFinite(value)));
        Assert.True(hugeBounds.Height > 0);
    }

    /// <summary>
    ///     Validates that the largest size that is a finite single is measured, and that a text of an unmeasurable size does not poison a union of bounds.
    /// </summary>
    [Fact]
    public void TextMeasurer_LargestSingleSizeIsMeasuredAndUnmeasurableBoundsAreEmpty()
    {
        // Arrange
        var measurer = new TextMeasurer();

        // Assert: the largest size that is a finite single is measured (a width that is not a number would not be acceptable either)
        var largest = measurer.MeasureWidth("Hi", new TextFont("sans-serif", 3e38));
        Assert.False(double.IsNaN(largest));

        // Assert: a union with the empty box of an unmeasurable text stays finite
        var visible = measurer.GetBounds(new SceneText("t", 0, 0, ["Hi"]) { FontSize = 10, Baseline = "top" });
        var union = visible.Union(measurer.GetBounds(new SceneText("t", 0, 0, ["Hi"]) { FontSize = 1e300 }));
        Assert.All([union.X1, union.Y1, union.X2, union.Y2], value => Assert.True(double.IsFinite(value)));
        Assert.Equal(visible.X2, union.X2, 6);
        Assert.Equal(visible.Y2, union.Y2, 6);
    }
}
