using System.Text;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Fonts;
using DemaConsulting.CanvasNet.Svg.ModelRenderer;
using DemaConsulting.CanvasNet.Svg.Serialization;
using DemaConsulting.Fonts;
using DemaConsulting.Fonts.Liberation;
using DemaConsulting.Fonts.Montserrat;

namespace DemaConsulting.CanvasNet.Svg.Tests;

/// <summary>
///     Unit tests for the selection of a face by <c>font-weight</c> when an SVG <c>text</c> is drawn with a default
///     (not caller-registered) family: a weight number or keyword picks the face of that weight, the face of the nearest
///     weight by the CSS Fonts Level 4 rule when the family lacks it, and <c>bolder</c>/<c>lighter</c> compute from the
///     inherited weight by the CSS table. Montserrat (Light 300, Regular 400, Bold 700, ExtraBold 800, Italic, and Bold
///     Italic) has more than two weights, so it tells the weights apart; Liberation (Regular and Bold) proves that the
///     results for 400 and 700 are what they were. Every expectation is a pixel-for-pixel comparison against the same
///     text drawn with the expected face registered by the caller, and no test consults the installed fonts.
/// </summary>
public class SvgFontWeightTests
{
    /// <summary>The probe text: ascenders, descenders, and round and straight strokes.</summary>
    private const string ProbeText = "Hamburg";

    /// <summary>The loader options that never consult the host's installed fonts, so a machine that has Montserrat is no different.</summary>
    private static readonly SvgLoadOptions NoSystemFonts = new() { UseSystemFonts = false };

    /// <summary>Gets the Montserrat face of a name used in the theory data.</summary>
    /// <param name="name">Light, Regular, Bold, ExtraBold, Italic, or BoldItalic.</param>
    /// <returns>The face.</returns>
    private static FontFace Montserrat(string name) => name switch
    {
        "Light" => MontserratFonts.Light,
        "Regular" => MontserratFonts.Regular,
        "Bold" => MontserratFonts.Bold,
        "ExtraBold" => MontserratFonts.ExtraBold,
        "Italic" => MontserratFonts.Italic,
        "BoldItalic" => MontserratFonts.BoldItalic,
        _ => throw new ArgumentOutOfRangeException(nameof(name), name, "Not a Montserrat face"),
    };

    /// <summary>Wraps a <c>text</c> element that draws the probe text inside a 240x60 document.</summary>
    /// <param name="open">The opening markup before the text (groups and style sheets).</param>
    /// <param name="textAttributes">The attributes of the <c>text</c> element.</param>
    /// <param name="close">The closing markup after the text.</param>
    private static string BuildSvg(string open, string textAttributes, string close = "") =>
        $"<svg viewBox='0 0 240 60'>{open}<text x='5' y='45' font-size='40' fill='black' {textAttributes}>{ProbeText}</text>{close}</svg>";

    /// <summary>Rasterizes a document with the 240x60 probe geometry and no installed fonts.</summary>
    /// <param name="svg">The document.</param>
    /// <param name="fonts">The caller-registered faces, or <see langword="null"/>.</param>
    private static Surface Render(string svg, IReadOnlyDictionary<string, IReadOnlyList<SvgFontFace>>? fonts = null)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(svg));
        return SvgCodec.LoadWithFontFaces(stream, 240, 60, fonts, NoSystemFonts);
    }

    /// <summary>
    ///     Draws the probe text with <paramref name="face"/> registered by the caller as the only face of the family
    ///     <c>Ref</c>: the oracle that each expectation compares with.
    /// </summary>
    /// <param name="face">The face that must have been drawn.</param>
    private static Surface Oracle(FontFace face)
    {
        var fonts = new Dictionary<string, IReadOnlyList<SvgFontFace>> { ["Ref"] = [new SvgFontFace(FontChain.Load(face))] };
        return Render(BuildSvg(string.Empty, "font-family='Ref'"), fonts);
    }

    /// <summary>Asserts that a document draws the probe text with the face.</summary>
    /// <param name="svg">The document.</param>
    /// <param name="expected">The face that must have been drawn.</param>
    private static void AssertDrawsWith(string svg, FontFace expected)
    {
        using var actual = Render(svg);
        using var reference = Oracle(expected);
        Assert.True(CountInk(actual) > 0, "The text drew no ink.");
        Assert.True(SameSurface(reference, actual), $"The text was not drawn with {expected.FileName}.");
    }

    /// <summary>Counts the pixels that received any ink.</summary>
    /// <param name="surface">The surface.</param>
    private static int CountInk(Surface surface)
    {
        var count = 0;
        for (var y = 0; y < surface.Height; y++)
        {
            for (var x = 0; x < surface.Width; x++)
            {
                if (surface[x, y].A > 0)
                {
                    count++;
                }
            }
        }

        return count;
    }

    /// <summary>Tells whether two surfaces have the same size and pixels.</summary>
    /// <param name="first">The first surface.</param>
    /// <param name="second">The second surface.</param>
    private static bool SameSurface(Surface first, Surface second)
    {
        if (first.Width != second.Width || first.Height != second.Height)
        {
            return false;
        }

        for (var y = 0; y < first.Height; y++)
        {
            for (var x = 0; x < first.Width; x++)
            {
                if (first[x, y] != second[x, y])
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>
    ///     Proves that a <c>font-weight</c> number selects the Montserrat face of that weight, and the face of the nearest
    ///     weight by CSS when the family has none: Light (300), Regular (400), Bold (700), and ExtraBold (800).
    /// </summary>
    /// <param name="weight">The <c>font-weight</c> value.</param>
    /// <param name="face">The Montserrat face that must be drawn.</param>
    [Theory]
    [InlineData("100", "Light")]
    [InlineData("200", "Light")]
    [InlineData("300", "Light")]
    [InlineData("350", "Light")]
    [InlineData("399", "Light")]
    [InlineData("400", "Regular")]
    [InlineData("450", "Regular")]
    [InlineData("500", "Regular")]
    [InlineData("550", "Bold")]
    [InlineData("600", "Bold")]
    [InlineData("700", "Bold")]
    [InlineData("750", "ExtraBold")]
    [InlineData("800", "ExtraBold")]
    [InlineData("900", "ExtraBold")]
    [InlineData("1000", "ExtraBold")]
    [InlineData("1", "Light")]
    [InlineData("normal", "Regular")]
    [InlineData("bold", "Bold")]
    [InlineData("300.5", "Light")]
    public void SvgFontWeight_Montserrat_WeightNumberOrKeyword_DrawsFaceOfNearestWeight(string weight, string face)
    {
        // Arrange
        var svg = BuildSvg(string.Empty, $"font-family='Montserrat' font-weight='{weight}'");

        // Act and assert
        AssertDrawsWith(svg, Montserrat(face));
    }

    /// <summary>
    ///     Proves that the weight comes from every source of the cascade: the <c>style</c> attribute, a style sheet rule, and
    ///     the <c>font</c> shorthand, and that it is inherited from a group.
    /// </summary>
    /// <param name="open">The markup before the text.</param>
    /// <param name="textAttributes">The attributes of the text element.</param>
    /// <param name="face">The Montserrat face that must be drawn.</param>
    [Theory]
    [InlineData("", "font-family='Montserrat' style='font-weight: 300'", "Light")]
    [InlineData("<style>text { font-family: Montserrat; font-weight: 800 }</style>", "", "ExtraBold")]
    [InlineData("<style>.heavy { font-weight: 800 }</style>", "font-family='Montserrat' class='heavy'", "ExtraBold")]
    [InlineData("", "style='font: 300 40px Montserrat'", "Light")]
    [InlineData("", "style='font: bold 40px Montserrat'", "Bold")]
    [InlineData("<g font-family='Montserrat' font-weight='300'>", "", "Light")]
    [InlineData("<g font-family='Montserrat' font-weight='300'>", "font-weight='800'", "ExtraBold")]
    [InlineData("<g font-family='Montserrat' font-weight='800'>", "font-weight='inherit'", "ExtraBold")]
    [InlineData("<g font-family='Montserrat' font-weight='800'>", "font-weight='initial'", "Regular")]
    public void SvgFontWeight_Montserrat_WeightFromTheCascade_DrawsFaceOfThatWeight(string open, string textAttributes, string face)
    {
        // Arrange: a group that is open is closed after the text
        var svg = BuildSvg(open, textAttributes, open.StartsWith("<g", StringComparison.Ordinal) ? "</g>" : string.Empty);

        // Act and assert
        AssertDrawsWith(svg, Montserrat(face));
    }

    /// <summary>
    ///     Proves that a <c>font-weight</c> that is not a valid weight (not a number, not finite, an overflow, or outside 1 to
    ///     1000, or empty) is ignored from every source - the presentation attribute, the <c>style</c> attribute, and a style
    ///     sheet rule - and never throws, so the weight of the group around the text (Light, 300) is kept.
    /// </summary>
    /// <param name="value">The invalid <c>font-weight</c> value.</param>
    [Theory]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    [InlineData("-Infinity")]
    [InlineData("1e309")]
    [InlineData("0")]
    [InlineData("1001")]
    [InlineData("-5")]
    [InlineData("")]
    public void SvgFontWeight_InvalidWeight_IsIgnoredAndKeepsTheInheritedWeight(string value)
    {
        // Arrange: the same invalid value from the attribute, the style attribute, and a style sheet
        var attribute = BuildSvg("<g font-family='Montserrat' font-weight='300'>", $"font-weight='{value}'", "</g>");
        var inline = BuildSvg("<g font-family='Montserrat' font-weight='300'>", $"style='font-weight: {value}'", "</g>");
        var sheet = BuildSvg($"<style>.bad {{ font-weight: {value} }}</style><g font-family='Montserrat' font-weight='300'>", "class='bad'", "</g>");

        // Act and assert: each draws the Light face of the inherited weight
        AssertDrawsWith(attribute, Montserrat("Light"));
        AssertDrawsWith(inline, Montserrat("Light"));
        AssertDrawsWith(sheet, Montserrat("Light"));
    }

    /// <summary>
    ///     Proves that the typed parser of <c>font-weight</c> rejects a value that is not a weight - NaN, the infinities, an
    ///     overflow, zero, a negative number, a number above 1000, and an empty value - without throwing.
    /// </summary>
    /// <param name="value">The invalid value.</param>
    [Theory]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    [InlineData("-Infinity")]
    [InlineData("1e309")]
    [InlineData("0")]
    [InlineData("1001")]
    [InlineData("-5")]
    [InlineData("")]
    public void SvgFontWeight_TryParseFontWeight_InvalidValue_ReturnsFalse(string value)
    {
        // Act
        var parsed = SvgValueParser.TryParseFontWeight(value, out _);

        // Assert
        Assert.False(parsed);
    }

    /// <summary>
    ///     Proves that the weight and the style select the face together: italic Montserrat has the faces at 400 and 700,
    ///     so the nearest weight of the italic faces is drawn.
    /// </summary>
    /// <param name="weight">The <c>font-weight</c> value.</param>
    /// <param name="face">The Montserrat face that must be drawn.</param>
    [Theory]
    [InlineData("300", "Italic")]
    [InlineData("400", "Italic")]
    [InlineData("500", "Italic")]
    [InlineData("600", "BoldItalic")]
    [InlineData("700", "BoldItalic")]
    [InlineData("800", "BoldItalic")]
    public void SvgFontWeight_Montserrat_WeightWithItalic_DrawsItalicFaceOfNearestWeight(string weight, string face)
    {
        // Arrange
        var svg = BuildSvg(string.Empty, $"font-family='Montserrat' font-style='italic' font-weight='{weight}'");

        // Act and assert
        AssertDrawsWith(svg, Montserrat(face));
    }

    /// <summary>
    ///     Proves that the faces of the weights are different drawings, so that the comparisons with the oracle tell them
    ///     apart.
    /// </summary>
    [Fact]
    public void SvgFontWeight_Montserrat_FacesOfDifferentWeights_DrawDifferently()
    {
        // Arrange and act
        using var light = Render(BuildSvg(string.Empty, "font-family='Montserrat' font-weight='300'"));
        using var regular = Render(BuildSvg(string.Empty, "font-family='Montserrat' font-weight='400'"));
        using var bold = Render(BuildSvg(string.Empty, "font-family='Montserrat' font-weight='700'"));
        using var extraBold = Render(BuildSvg(string.Empty, "font-family='Montserrat' font-weight='800'"));

        // Assert
        Surface[] all = [light, regular, bold, extraBold];
        for (var i = 0; i < all.Length; i++)
        {
            for (var j = i + 1; j < all.Length; j++)
            {
                Assert.False(SameSurface(all[i], all[j]), $"Faces {i} and {j} drew the same pixels.");
            }
        }
    }

    /// <summary>
    ///     Proves that <c>bolder</c> and <c>lighter</c> compute from the inherited weight by the table of CSS Fonts 4, in
    ///     chains of groups: bolder is 400 below 350, 700 from 350, 900 from 550, and unchanged from 900; lighter is 100 from
    ///     100 to 549 (a weight below 100 stays), 400 from 550, and 700 from 750.
    /// </summary>
    /// <param name="open">The groups that open before the text.</param>
    /// <param name="textAttributes">The attributes of the text element.</param>
    /// <param name="face">The Montserrat face that must be drawn.</param>
    [Theory]
    [InlineData("<g font-weight='400'>", "font-weight='bolder'", "Bold")]
    [InlineData("<g font-weight='100'>", "font-weight='bolder'", "Regular")]
    [InlineData("<g font-weight='349'>", "font-weight='bolder'", "Regular")]
    [InlineData("<g font-weight='349.9'>", "font-weight='bolder'", "Regular")]
    [InlineData("<g font-weight='350'>", "font-weight='bolder'", "Bold")]
    [InlineData("<g font-weight='549'>", "font-weight='bolder'", "Bold")]
    [InlineData("<g font-weight='550'>", "font-weight='bolder'", "ExtraBold")]
    [InlineData("<g font-weight='900'>", "font-weight='bolder'", "ExtraBold")]
    [InlineData("<g font-weight='1'>", "font-weight='bolder'", "Regular")]
    [InlineData("<g font-weight='749'>", "font-weight='bolder'", "ExtraBold")]
    [InlineData("<g font-weight='750'>", "font-weight='bolder'", "ExtraBold")]
    [InlineData("<g font-weight='899'>", "font-weight='bolder'", "ExtraBold")]
    [InlineData("<g font-weight='1000'>", "font-weight='bolder'", "ExtraBold")]
    [InlineData("<g font-weight='1'>", "font-weight='lighter'", "Light")]
    [InlineData("<g font-weight='349'>", "font-weight='lighter'", "Light")]
    [InlineData("<g font-weight='350'>", "font-weight='lighter'", "Light")]
    [InlineData("<g font-weight='899'>", "font-weight='lighter'", "Bold")]
    [InlineData("<g font-weight='1000'>", "font-weight='lighter'", "Bold")]
    [InlineData("<g font-weight='300'>", "font-weight='bolder'", "Regular")]
    [InlineData("<g font-weight='400'><g font-weight='bolder'>", "font-weight='bolder'", "ExtraBold")]
    [InlineData("<g font-weight='900'>", "font-weight='lighter'", "Bold")]
    [InlineData("<g font-weight='900'><g font-weight='lighter'>", "font-weight='lighter'", "Regular")]
    [InlineData("<g font-weight='900'><g font-weight='lighter'><g font-weight='lighter'>", "font-weight='lighter'", "Light")]
    [InlineData("<g font-weight='750'>", "font-weight='lighter'", "Bold")]
    [InlineData("<g font-weight='749'>", "font-weight='lighter'", "Regular")]
    [InlineData("<g font-weight='550'>", "font-weight='lighter'", "Regular")]
    [InlineData("<g font-weight='549'>", "font-weight='lighter'", "Light")]
    [InlineData("<g font-weight='400'>", "font-weight='lighter'", "Light")]
    [InlineData("<g font-weight='100'>", "font-weight='lighter'", "Light")]
    [InlineData("", "font-weight='bolder'", "Bold")]
    [InlineData("", "font-weight='lighter'", "Light")]
    [InlineData("<g font-weight='bold'>", "font-weight='lighter'", "Regular")]
    [InlineData("<g font-weight='bold'>", "font-weight='bolder'", "ExtraBold")]
    [InlineData("<g font-weight='800'>", "style='font-weight: lighter'", "Bold")]
    [InlineData("<g font-weight='300'>", "style='font: bolder 40px Montserrat'", "Regular")]
    public void SvgFontWeight_Montserrat_BolderAndLighter_ComputeFromInheritedWeightByCssTable(string open, string textAttributes, string face)
    {
        // Arrange: every group is closed after the text, the family is set on the outermost element
        var groups = open.Split("<g", StringSplitOptions.RemoveEmptyEntries).Length;
        var svg = BuildSvg("<g font-family='Montserrat'>" + open, textAttributes, string.Concat(Enumerable.Repeat("</g>", groups + 1)));

        // Act and assert
        AssertDrawsWith(svg, Montserrat(face));
    }

    /// <summary>
    ///     Proves that <c>bolder</c> leaves an inherited weight of 900 or more unchanged (CSS Fonts 4, "Relative weights"),
    ///     with a registered family whose faces are at 900 and 1000, so that a result of 900 is told from 1000: <c>bolder</c>
    ///     of 1000 is the face at 1000, <c>bolder</c> of 900 is the face at 900, and <c>bolder</c> of 899 is the face at 900.
    /// </summary>
    /// <param name="inherited">The inherited weight.</param>
    /// <param name="face">The Montserrat face registered at the computed weight.</param>
    [Theory]
    [InlineData("899", "Regular")]
    [InlineData("900", "Regular")]
    [InlineData("1000", "Bold")]
    public void SvgFontWeight_RegisteredFaces_BolderAtOrAbove900_KeepsInheritedWeight(string inherited, string face)
    {
        // Arrange: Regular is registered at 900 and Bold at 1000
        var fonts = new Dictionary<string, IReadOnlyList<SvgFontFace>>
        {
            ["Multi"] = [new SvgFontFace(FontChain.Load(MontserratFonts.Regular), 900), new SvgFontFace(FontChain.Load(MontserratFonts.Bold), 1000)]
        };
        var svg = BuildSvg($"<g font-family='Multi' font-weight='{inherited}'>", "font-weight='bolder'", "</g>");

        // Act
        using var actual = Render(svg, fonts);

        // Assert
        using var reference = Oracle(Montserrat(face));
        Assert.True(CountInk(actual) > 0, "The text drew no ink.");
        Assert.True(SameSurface(reference, actual), $"The text was not drawn with the {face} face.");
    }

    /// <summary>
    ///     Proves that a relative weight of a <c>tspan</c> and of a style sheet rule is computed from the weight of the
    ///     parent element, not from the initial weight.
    /// </summary>
    [Fact]
    public void SvgFontWeight_Montserrat_RelativeWeightInTspanAndStyleSheet_ComputesFromParentWeight()
    {
        // Arrange: a text of weight 300 whose tspan is bolder (400), and a rule that makes the text of class b lighter than 800 (700)
        var tspan = "<svg viewBox='0 0 240 60'><text x='5' y='45' font-size='40' font-family='Montserrat' font-weight='300'>" +
                    "<tspan font-weight='bolder'>Hamburg</tspan></text></svg>";
        var rule = "<svg viewBox='0 0 240 60'><style>.b { font-weight: lighter }</style><g font-weight='800'>" +
                   "<text x='5' y='45' font-size='40' font-family='Montserrat' class='b'>Hamburg</text></g></svg>";

        // Act
        using var tspanDrawing = Render(tspan);
        using var ruleDrawing = Render(rule);

        // Assert: the tspan draws the Regular face, the rule the Bold face
        using var regular = Oracle(MontserratFonts.Regular);
        using var bold = Oracle(MontserratFonts.Bold);
        Assert.True(SameSurface(regular, tspanDrawing));
        Assert.True(SameSurface(bold, ruleDrawing));
    }

    /// <summary>
    ///     Proves that the results for 400 and 700 are what they were with a bold flag: for the generic families, upright and
    ///     italic, the weight 400 draws the Regular face and 700 the Bold face of Liberation, and so do the keywords.
    /// </summary>
    /// <param name="family">The <c>font-family</c> value.</param>
    /// <param name="serif">Whether the design is serif.</param>
    /// <param name="mono">Whether the design is monospace.</param>
    /// <param name="italic">Whether the style is italic.</param>
    [Theory]
    [InlineData("sans-serif", false, false, false)]
    [InlineData("sans-serif", false, false, true)]
    [InlineData("serif", true, false, false)]
    [InlineData("serif", true, false, true)]
    [InlineData("monospace", false, true, false)]
    [InlineData("monospace", false, true, true)]
    public void SvgFontWeight_Liberation_RegularAndBold_AreUnchanged(string family, bool serif, bool mono, bool italic)
    {
        // Arrange
        var style = italic ? "font-style='italic'" : string.Empty;
        var regular = FontChain.Standard.FindDefault(serif, mono, false, italic)!;
        var bold = FontChain.Standard.FindDefault(serif, mono, true, italic)!;

        // Act and assert
        AssertDrawsWith(BuildSvg(string.Empty, $"font-family='{family}' {style} font-weight='400'"), regular);
        AssertDrawsWith(BuildSvg(string.Empty, $"font-family='{family}' {style} font-weight='normal'"), regular);
        AssertDrawsWith(BuildSvg(string.Empty, $"font-family='{family}' {style}"), regular);
        AssertDrawsWith(BuildSvg(string.Empty, $"font-family='{family}' {style} font-weight='700'"), bold);
        AssertDrawsWith(BuildSvg(string.Empty, $"font-family='{family}' {style} font-weight='bold'"), bold);
    }

    /// <summary>
    ///     Proves that a family without the weight takes the nearest face by CSS: Liberation Sans has Regular and Bold only,
    ///     so the light weights draw Regular, 600 and above draw Bold, and 501 to 599, which drew Regular before, now draw
    ///     the heavier face as CSS says.
    /// </summary>
    /// <param name="weight">The <c>font-weight</c> value.</param>
    /// <param name="bold">Whether the Bold face must be drawn.</param>
    [Theory]
    [InlineData("1", false)]
    [InlineData("100", false)]
    [InlineData("300", false)]
    [InlineData("500", false)]
    [InlineData("501", true)]
    [InlineData("550", true)]
    [InlineData("599", true)]
    [InlineData("600", true)]
    [InlineData("800", true)]
    [InlineData("900", true)]
    [InlineData("1000", true)]
    public void SvgFontWeight_Liberation_WeightMissingFromFamily_DrawsNearestFace(string weight, bool bold)
    {
        // Arrange
        var svg = BuildSvg(string.Empty, $"font-family='Liberation Sans' font-weight='{weight}'");

        // Act and assert
        AssertDrawsWith(svg, bold ? LiberationFonts.SansBold : LiberationFonts.SansRegular);
    }

    /// <summary>
    ///     Proves that a weight outside 1 to 1000, which a model built in code can state, never fails the selection: it is
    ///     brought into the range, so the lightest and the heaviest face are drawn.
    /// </summary>
    /// <param name="weight">The computed weight.</param>
    /// <param name="face">The Montserrat face that must be drawn.</param>
    [Theory]
    [InlineData(0, "Light")]
    [InlineData(-400, "Light")]
    [InlineData(int.MinValue, "Light")]
    [InlineData(1001, "ExtraBold")]
    [InlineData(int.MaxValue, "ExtraBold")]
    public void SvgFontWeight_ResolveFontCore_WeightOutsideRange_IsClampedAndSelectsExtremeFace(int weight, string face)
    {
        // Arrange
        var resolver = FontChain.CreateResolver(new FontResolverOptions { UseSystemFonts = false }, TestContext.Current.CancellationToken);

        // Act
        var font = SvgRenderSupport.ResolveFontCore(null, resolver, "Montserrat", weight, SvgFontStyle.Normal);

        // Assert
        Assert.Same(FontChain.Load(Montserrat(face)), font);
    }

    /// <summary>
    ///     Proves that a face that the caller registered is still chosen by the codec's own closest-face policy, whatever
    ///     the default resolver would draw: registering Montserrat Regular only makes the weight 800 draw Regular.
    /// </summary>
    [Fact]
    public void SvgFontWeight_RegisteredFace_StillChosenByRegisteredFacePolicy()
    {
        // Arrange: Montserrat registered by the caller with its Regular face only
        var fonts = new Dictionary<string, IReadOnlyList<SvgFontFace>> { ["Montserrat"] = [new SvgFontFace(FontChain.Load(MontserratFonts.Regular))] };
        var svg = BuildSvg(string.Empty, "font-family='Montserrat' font-weight='800'");

        // Act
        using var actual = Render(svg, fonts);

        // Assert: the registered face, not the ExtraBold of the default resolution
        using var regular = Oracle(MontserratFonts.Regular);
        Assert.True(SameSurface(regular, actual));
    }
}
