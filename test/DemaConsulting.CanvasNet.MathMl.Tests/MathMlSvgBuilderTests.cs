using System.Xml.Linq;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Svg.Model;

namespace DemaConsulting.CanvasNet.MathMl.Tests;

/// <summary>
///     Unit tests of the SVG producer: the structure of the typed model that an equation is exported as (text for the
///     glyphs of characters, paths for glyphs no character stands for, rectangles for rules, backgrounds, and borders),
///     the SVG text the writer makes of it, and the shared limits and options of the render.
/// </summary>
public class MathMlSvgBuilderTests
{
    /// <summary>The mathematical italic small x, which the <c>mi</c> element maps a lone letter x to.</summary>
    private const int MathItalicSmallX = 0x1D465;

    /// <summary>
    ///     Exports an equation given by its content.
    /// </summary>
    /// <param name="content">The content of the <c>math</c> element.</param>
    /// <param name="attributes">The attributes of the <c>math</c> element, or empty.</param>
    /// <param name="options">The options, or null for a scale of 1.</param>
    /// <returns>The SVG picture.</returns>
    private static MathMlSvgPicture Export(string content, string attributes = "", MathMlRenderOptions? options = null)
    {
        var document = MathMlDocument.Parse(MathMlTestHelpers.Math(content, attributes));
        return document.RenderSvg(options ?? new MathMlRenderOptions(), TestContext.Current.CancellationToken);
    }

    /// <summary>
    ///     Gets the nodes of the root of a picture.
    /// </summary>
    /// <param name="picture">The picture.</param>
    /// <returns>The children of the root element.</returns>
    private static List<SvgNode> Nodes(MathMlSvgPicture picture) => [.. picture.Document.Root.Children];

    /// <summary>
    ///     Gets the characters that the <c>text</c> nodes of a picture hold, in order.
    /// </summary>
    /// <param name="picture">The picture.</param>
    /// <returns>The characters.</returns>
    private static List<string> TextContents(MathMlSvgPicture picture) =>
        [.. Nodes(picture).OfType<SvgText>().Select(text => string.Concat(text.Content.OfType<SvgTextRun>().Select(run => run.Raw)))];

    /// <summary>
    ///     Validates that the digits and letters of an equation are text at the exact position of their glyphs, in the
    ///     bundled math font, with the size, weight, style, and fill of the token.
    /// </summary>
    [Fact]
    public void CanvasNetMathMl_SvgBuilder_Tokens_AreTextWithFontAndPosition()
    {
        // Arrange
        var options = new MathMlRenderOptions { Scale = 2, Color = new Rgba32(10, 20, 30, 255) };

        // Act
        var picture = Export("<mi>x</mi><mo>+</mo><mn>12</mn>", options: options);
        var texts = Nodes(picture).OfType<SvgText>().ToList();

        // Assert
        Assert.Equal([char.ConvertFromUtf32(MathItalicSmallX), "+", "1", "2"], TextContents(picture));
        Assert.All(texts, text =>
        {
            Assert.Equal(MathMlSvgBuilder.BundledFontFamily, text.Style.FontFamily.Value![0]);
            Assert.Equal(new SvgFontWeight(SvgFontWeightKind.Number, 400), text.Style.FontWeight.Value);
            Assert.Equal(SvgFontSlant.Normal, text.Style.FontStyle.Value);
            Assert.Equal(32, text.Style.FontSize.Value.Length.Value);
            Assert.Equal(new SvgPaintColor(new Rgba32(10, 20, 30, 255)), text.Style.Fill.Value);
            Assert.Single(text.Position.X);
            Assert.Single(text.Position.Y);
        });

        // The pen positions grow along the baseline, which is the same for every glyph of the row
        Assert.Equal(texts.OrderBy(text => text.Position.X[0].Value).Select(text => text.Position.X[0].Value), texts.Select(text => text.Position.X[0].Value));
        Assert.Single(texts.Select(text => text.Position.Y[0].Value).Distinct());
    }

    /// <summary>
    ///     Validates that a character outside the Basic Multilingual Plane is one text of a surrogate pair, and that the
    ///     document is the size of the raster picture.
    /// </summary>
    [Fact]
    public void CanvasNetMathMl_SvgBuilder_SupplementaryCharacter_IsOneTextWithSurrogatePair()
    {
        // Arrange
        var document = MathMlDocument.Parse(MathMlTestHelpers.Math("<mi>x</mi>"));

        // Act
        var picture = document.RenderSvg(null, TestContext.Current.CancellationToken);
        using var surface = document.Render(null, TestContext.Current.CancellationToken);

        // Assert
        var text = Assert.Single(Nodes(picture).OfType<SvgText>());
        var run = Assert.IsType<SvgTextRun>(Assert.Single(text.Content));
        Assert.Equal(2, run.Raw.Length);
        Assert.True(char.IsSurrogatePair(run.Raw[0], run.Raw[1]));
        Assert.Equal((surface.Width, surface.Height), (picture.Width, picture.Height));
        Assert.Equal((float)picture.Width, picture.Document.Root.Width!.Value.Value);
        Assert.Equal(new SvgViewBox(0, 0, picture.Width, picture.Height), picture.Document.Root.ViewBox);
    }

    /// <summary>
    ///     Validates that a fraction is its bar as a rectangle and its numerator and denominator as text, and that the
    ///     text alternative of the equation is the title of the document.
    /// </summary>
    [Fact]
    public void CanvasNetMathMl_SvgBuilder_Fraction_IsRuleAndText()
    {
        // Arrange and Act
        var picture = Export("<mfrac><mn>1</mn><mn>2</mn></mfrac>", "alttext=\"one half\"");
        var nodes = Nodes(picture);

        // Assert
        var bar = Assert.Single(nodes.OfType<SvgRect>());
        Assert.True(bar.Width.Value > bar.Height.Value);
        Assert.Equal(["1", "2"], TextContents(picture));
        Assert.Empty(nodes.OfType<SvgPath>());
        Assert.Equal("one half", picture.Document.Root.Title);
    }

    /// <summary>
    ///     Validates that a square root draws the glyph of its surd no character stands for as a path, and the overbar as a
    ///     rectangle, in the order of the raster passes (glyphs first, rules after).
    /// </summary>
    [Fact]
    public void CanvasNetMathMl_SvgBuilder_Root_IsPathAndRule()
    {
        // Arrange and Act
        var picture = Export("<msqrt><mi>x</mi></msqrt>");
        var nodes = Nodes(picture);

        // Assert
        Assert.NotEmpty(nodes.OfType<SvgPath>());
        Assert.NotEmpty(nodes.OfType<SvgRect>());
        Assert.Single(nodes.OfType<SvgText>());
        Assert.True(nodes.FindLastIndex(node => node is SvgPath) < nodes.FindIndex(node => node is SvgRect));
        Assert.All(nodes.OfType<SvgPath>(), path => Assert.False(path.D.ToPath().Subpaths.Count == 0));
    }

    /// <summary>
    ///     Validates that scripts are text at smaller font sizes than their base.
    /// </summary>
    [Fact]
    public void CanvasNetMathMl_SvgBuilder_Scripts_AreTextAtSmallerSizes()
    {
        // Arrange and Act
        var picture = Export("<msubsup><mi>x</mi><mn>1</mn><mn>2</mn></msubsup>");
        var sizes = Nodes(picture).OfType<SvgText>().Select(text => text.Style.FontSize.Value.Length.Value).ToList();

        // Assert
        Assert.Equal(3, sizes.Count);
        Assert.Equal(16, sizes[0]);
        Assert.All(sizes.Skip(1), size => Assert.True(size < 16));
    }

    /// <summary>
    ///     Validates that stretched fences are paths (the size variants and assembly pieces of the math font, which no
    ///     character stands for), while the characters between them stay text.
    /// </summary>
    [Fact]
    public void CanvasNetMathMl_SvgBuilder_StretchyFences_ArePaths()
    {
        // Arrange and Act
        var picture = Export("<mrow><mo>(</mo><mfrac><mi>a</mi><mi>b</mi></mfrac><mo>)</mo></mrow>");
        var nodes = Nodes(picture);

        // Assert
        Assert.True(nodes.OfType<SvgPath>().Count() >= 2);
        Assert.Equal(2, nodes.OfType<SvgText>().Count());
        Assert.DoesNotContain("(", TextContents(picture));
    }

    /// <summary>
    ///     Validates that a fenced matrix is its entries as text and its brackets as paths.
    /// </summary>
    [Fact]
    public void CanvasNetMathMl_SvgBuilder_Matrix_IsTextEntriesAndPathBrackets()
    {
        // Arrange and Act
        var picture = Export(
            "<mrow><mo>[</mo><mtable><mtr><mtd><mn>1</mn></mtd><mtd><mn>2</mn></mtd></mtr><mtr><mtd><mn>3</mn></mtd><mtd><mn>4</mn></mtd></mtr></mtable><mo>]</mo></mrow>");

        // Assert
        Assert.Equal(["1", "2", "3", "4"], TextContents(picture).Order());
        Assert.True(Nodes(picture).OfType<SvgPath>().Any());
    }

    /// <summary>
    ///     Validates that a background and a border are rectangles: the background first, the four sides of the border
    ///     last, with the size of the box.
    /// </summary>
    [Fact]
    public void CanvasNetMathMl_SvgBuilder_BackgroundAndBorder_AreRectangles()
    {
        // Arrange and Act
        var picture = Export("<merror><mtext>x</mtext></merror>");
        var nodes = Nodes(picture);

        // Assert: one background of the box and four sides of the border, with the text between them
        Assert.IsType<SvgRect>(nodes[0]);
        Assert.IsType<SvgText>(nodes[1]);
        Assert.Equal(4, nodes.Skip(2).OfType<SvgRect>().Count());
        Assert.Equal(6, nodes.Count);
    }

    /// <summary>
    ///     Validates that the background of the options is the first rectangle of the picture and has its size, and that
    ///     without one the picture is transparent.
    /// </summary>
    [Fact]
    public void CanvasNetMathMl_SvgBuilder_Background_IsTheFirstRectangleOfThePicture()
    {
        // Arrange
        var background = new Rgba32(1, 2, 3, 255);

        // Act
        var plain = Export("<mn>1</mn>");
        var filled = Export("<mn>1</mn>", options: new MathMlRenderOptions { Background = background });
        var first = Assert.IsType<SvgRect>(Nodes(filled)[0]);

        // Assert
        Assert.Empty(Nodes(plain).OfType<SvgRect>());
        Assert.Equal(new SvgPaintColor(background), first.Style.Fill.Value);
        Assert.Equal((float)filled.Width, first.Width.Value);
        Assert.Equal((float)filled.Height, first.Height.Value);
    }

    /// <summary>
    ///     Validates that a phantom keeps its space and draws nothing, as the raster painter does.
    /// </summary>
    [Fact]
    public void CanvasNetMathMl_SvgBuilder_Phantom_DrawsNothing()
    {
        // Arrange and Act
        var picture = Export("<mrow><mphantom><mn>8</mn></mphantom><mn>1</mn></mrow>");

        // Assert
        Assert.Equal(["1"], TextContents(picture));
    }

    /// <summary>
    ///     Validates that the missing-glyph box (a character no bundled font has) is a path, not text.
    /// </summary>
    [Fact]
    public void CanvasNetMathMl_SvgBuilder_MissingGlyph_IsAPath()
    {
        // Arrange and Act
        var picture = Export("<mtext>&#xE000;</mtext>");

        // Assert
        Assert.Empty(Nodes(picture).OfType<SvgText>());
        Assert.Single(Nodes(picture).OfType<SvgPath>());
    }

    /// <summary>
    ///     Validates that the written SVG is well-formed XML in the SVG namespace, that reading it back gives an equal
    ///     document, and that writing is deterministic.
    /// </summary>
    [Fact]
    public void CanvasNetMathMl_SvgBuilder_WrittenSvg_IsWellFormedAndRoundTrips()
    {
        // Arrange
        var picture = Export(
            "<mrow><mo>(</mo><mfrac><mi>a</mi><msup><mi>b</mi><mn>2</mn></msup></mfrac><mo>)</mo><mo>=</mo><msqrt><mn>3</mn></msqrt></mrow>",
            "alttext=\"a &amp; b\"",
            new MathMlRenderOptions { Background = new Rgba32(255, 255, 255, 255) });

        // Act
        var text = picture.ToSvgText();
        var parsed = XDocument.Parse(text);
        var reread = SvgDocument.Parse(text);

        // Assert
        Assert.Equal("svg", parsed.Root!.Name.LocalName);
        Assert.Equal("http://www.w3.org/2000/svg", parsed.Root.Name.NamespaceName);
        Assert.Equal(picture.Width.ToString(System.Globalization.CultureInfo.InvariantCulture), parsed.Root.Attribute("width")!.Value);
        Assert.Equal("a & b", parsed.Root.Elements().First(element => element.Name.LocalName == "title").Value);
        Assert.Equal(picture.Document, reread);
        Assert.Empty(reread.Diagnostics.Items);
        Assert.Equal(text, picture.ToSvgText());
        Assert.DoesNotContain("<style", text, StringComparison.Ordinal);
        Assert.DoesNotContain("<script", text, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     Validates that the exact-size overload fits the equation into the box and gives a picture of that size, and
    ///     refuses a size outside the limits before any work.
    /// </summary>
    [Fact]
    public void CanvasNetMathMl_SvgBuilder_ExactSize_FitsTheBox()
    {
        // Arrange
        var document = MathMlDocument.Parse(MathMlTestHelpers.Math("<mfrac><mn>1</mn><mn>2</mn></mfrac>"));

        // Act
        var picture = document.RenderSvg(200, 100, null, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((200, 100), (picture.Width, picture.Height));
        Assert.Equal(new SvgViewBox(0, 0, 200, 100), picture.Document.Root.ViewBox);
        Assert.Throws<ArgumentOutOfRangeException>(() => document.RenderSvg(0, 10, null, TestContext.Current.CancellationToken));
        Assert.Throws<ArgumentOutOfRangeException>(() => document.RenderSvg(10, Surface.MaxDimension + 1, null, TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     Validates that the painted glyph limit applies to the SVG export as it does to the raster render, with the
    ///     same located limit failure.
    /// </summary>
    [Fact]
    public void CanvasNetMathMl_SvgBuilder_GlyphLimit_FailsAsTheRasterRenderDoes()
    {
        // Arrange
        var document = MathMlDocument.Parse(MathMlTestHelpers.Math("<mn>12345</mn>"));
        var options = new MathMlRenderOptions { Limits = new MathMlLimits { MaxPaintedGlyphs = 3 } };

        // Act
        var fromSvg = Assert.Throws<MathMlRenderException>(() => document.RenderSvg(options, TestContext.Current.CancellationToken));
        var fromRaster = Assert.Throws<MathMlRenderException>(() => document.Render(options, TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal(MathMlDiagnosticCodes.LimitExceeded, fromSvg.Code);
        Assert.Equal(fromRaster.Code, fromSvg.Code);
    }

    /// <summary>
    ///     Validates that a canceled token stops the export before any work, and that the reports of the equation reach the
    ///     handlers as they do for a render.
    /// </summary>
    [Fact]
    public void CanvasNetMathMl_SvgBuilder_CanceledToken_StopsAndReportsAreDelivered()
    {
        // Arrange
        var document = MathMlDocument.Parse(MathMlTestHelpers.Math("<mn>1</mn>"));
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        var (options, warnings, _) = MathMlTestHelpers.Collecting();
        var missing = MathMlDocument.Parse(MathMlTestHelpers.Math("<mtext>&#xE000;</mtext>"));

        // Act
        _ = missing.RenderSvg(options, TestContext.Current.CancellationToken);

        // Assert
        Assert.Throws<OperationCanceledException>(() => document.RenderSvg(null, canceled.Token));
        Assert.Contains(warnings, warning => warning.Code == MathMlDiagnosticCodes.TextMissingGlyph);
    }

    /// <summary>
    ///     Validates the font-family chain of every text: the math font of DemaConsulting.Fonts first, the math fonts of the common
    ///     systems, the CSS generic family <c>math</c>, and <c>serif</c> last, as written in the SVG.
    /// </summary>
    [Fact]
    public void CanvasNetMathMl_SvgBuilder_FontFamily_IsTheBundledFontThenFallbacksThenGenerics()
    {
        // Arrange and Act
        var picture = Export("<mi>x</mi><mo>+</mo><mn>1</mn>");
        var text = picture.ToSvgText();

        // Assert: the model, and the text a browser reads
        Assert.All(
            Nodes(picture).OfType<SvgText>(),
            node => Assert.Equal(
                ["Noto Sans Math", "STIX Two Math", "Cambria Math", "Latin Modern Math", "math", "serif"],
                node.Style.FontFamily.Value!.ToArray()));
        const string Chain = "font-family=\"'Noto Sans Math', 'STIX Two Math', 'Cambria Math', 'Latin Modern Math', math, serif\"";
        Assert.Equal(3, text.Split(Chain).Length - 1);
    }

    /// <summary>
    ///     Validates that the SVG depends on the named fonts: drawn by the SVG renderer with the family name of the math
    ///     font replaced by a family that no font has, the text does not have the pixels of the raster render (the
    ///     renderer resolves the other families of the list). The name <c>Noto Sans Math</c> itself resolves to the real
    ///     font in the standard chain of DemaConsulting.Fonts, so it needs no registration.
    /// </summary>
    [Fact]
    public void CanvasNetMathMl_SvgBuilder_WithoutTheNamedFont_DrawsOtherGlyphs()
    {
        // Arrange
        var document = MathMlDocument.Parse(MathMlTestHelpers.Math("<mn>1234</mn>"));
        using var raster = document.Render(new MathMlRenderOptions(), TestContext.Current.CancellationToken);
        var picture = document.RenderSvg(new MathMlRenderOptions(), TestContext.Current.CancellationToken);
        var svg = picture.ToSvgText().Replace(MathMlSvgBuilder.BundledFontFamily, "No Such Math Font", StringComparison.Ordinal);
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(svg));

        // Act
        using var unregistered = DemaConsulting.CanvasNet.Svg.SvgCodec.Load(stream, picture.Width, picture.Height, null, MathMlSvgParityTests.BundledFontsOnly);
        var (_, differing, total) = MathMlSvgParityTests.Compare(raster, unregistered, MathMlSvgParityTests.ChannelTolerance);

        // Assert
        Assert.True((double)differing / total > MathMlSvgParityTests.MaxDifferingFraction, $"{differing} of {total} pixels differ");
    }

    /// <summary>
    ///     Validates that the SVG text is the same text every time.
    /// </summary>
    [Fact]
    public void CanvasNetMathMl_SvgBuilder_SameEquation_GivesTheSameText()
    {
        // Arrange
        var document = MathMlDocument.Parse(MathMlTestHelpers.Math("<msup><mi>x</mi><mn>2</mn></msup>"));

        // Act
        var first = document.RenderSvg(null, TestContext.Current.CancellationToken).ToSvgText();
        var second = document.RenderSvg(null, TestContext.Current.CancellationToken).ToSvgText();

        // Assert
        Assert.Equal(first, second);
    }
}
