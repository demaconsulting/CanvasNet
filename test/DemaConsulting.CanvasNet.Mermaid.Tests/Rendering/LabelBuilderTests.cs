using System.Globalization;
using System.Text.Json.Nodes;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Fonts;
using DemaConsulting.CanvasNet.ImageSources;
using DemaConsulting.CanvasNet.Mermaid.Configuration;
using DemaConsulting.CanvasNet.Mermaid.Rendering;
using DemaConsulting.CanvasNet.Mermaid.Scenegraph;
using DemaConsulting.CanvasNet.Rendering;
using DemaConsulting.Fonts;
using DemaConsulting.Fonts.Montserrat;

namespace DemaConsulting.CanvasNet.Mermaid.Tests.Rendering;

/// <summary>
///     Tests of <see cref="LabelBuilder"/>: the line breaking of the upstream vectors, the markdown and plain-string
///     conversions, the HTML subset, the measurement rules of HTML and SVG labels, and Mermaid's text dimension,
///     wrapping and hyphenation utilities.
/// </summary>
public sealed class LabelBuilderTests
{
    /// <summary>The ascent of Liberation Sans in em (1854 of 2048 units).</summary>
    private const double LiberationAscent = 1854.0 / 2048;

    /// <summary>The default label font of the flowchart (Mermaid's font stack at 16 pixels, dark gray).</summary>
    private static readonly LabelFont Font = new("\"trebuchet ms\", verdana, arial, sans-serif", 16, false, false, new Rgba32(51, 51, 51, 255));

    /// <summary>The default message font of the sequence diagram (the top-level family and size of <c>setConf</c>).</summary>
    private static readonly MermaidFontConfig SequenceFont =
        new(MermaidConfigResolver.DefaultFontFamily, ConfigScalar.FromNumber(16), ConfigScalar.FromNumber(400));

    /// <summary>
    ///     Gets the cases with an HTML label of more than one line or more than one style.
    /// </summary>
    public static TheoryData<string> HtmlLineCases => ShapeVectors.Names(name =>
        name.StartsWith("label-", StringComparison.Ordinal) && name.EndsWith("-html", StringComparison.Ordinal) && name != "label-ignored-tag-html"
        || name.EndsWith("-long", StringComparison.Ordinal));

    /// <summary>
    ///     Gets the cases with an SVG label.
    /// </summary>
    public static TheoryData<string> SvgLineCases => ShapeVectors.Names(name => name.EndsWith("-svg", StringComparison.Ordinal));

    /// <summary>
    ///     Checks that an HTML label of a vector breaks into Mermaid's lines: the same line tops and line starts.
    /// </summary>
    /// <param name="name">The case.</param>
    [Theory]
    [MemberData(nameof(HtmlLineCases))]
    public void LabelBuilder_Build_UpstreamVectorHtml_MatchesLines(string name)
    {
        // Arrange
        var vector = ShapeVectors.Case(name);
        var expected = vector["expected"]![0]!.AsObject();
        if (expected["label"] is not JsonObject label)
        {
            return;
        }

        var fragments = label["lines"]!.AsArray().Select(item => item!.AsObject()).ToList();

        // Act
        var result = ShapeVectors.Draw(vector, chromeLabel: false);

        // Assert: one line per distinct top, starting where Mermaid's first fragment of the line starts
        var tops = fragments.Select(f => (double)f["y"]!).Distinct().Order().ToList();
        Assert.Equal(tops.Count, result.Label.Lines.Count);
        for (var i = 0; i < tops.Count; i++)
        {
            var first = fragments.Where(f => Math.Abs((double)f["y"]! - tops[i]) < 1e-9).Min(f => (double)f["x"]!);
            var line = result.Label.Lines[i];
            var ascent = Math.Round(LiberationAscent * line.Runs.Max(run => run.Font.Size), MidpointRounding.AwayFromZero);
            Assert.True(Math.Abs(line.X - first) <= 0.02, $"{name}: line {i} starts at {line.X}, Mermaid {first}");
            Assert.True(Math.Abs(line.Baseline - ascent - tops[i]) <= 0.02, $"{name}: line {i} text top {line.Baseline - ascent}, Mermaid {tops[i]}");
        }
    }

    /// <summary>
    ///     Checks that an SVG label of a vector breaks into Mermaid's lines with the same text.
    /// </summary>
    /// <param name="name">The case.</param>
    [Theory]
    [MemberData(nameof(SvgLineCases))]
    public void LabelBuilder_Build_UpstreamVectorSvg_MatchesLines(string name)
    {
        // Arrange
        var vector = ShapeVectors.Case(name);
        var expected = vector["expected"]![0]!.AsObject();
        if (expected["label"] is not JsonObject label)
        {
            return;
        }

        var lines = label["lines"]!.AsArray().Select(item => (string)item!["text"]!).Where(text => text.Length > 0).ToList();

        // Act
        var result = ShapeVectors.Draw(vector, chromeLabel: false);
        var actual = result.Label.Lines.Select(line => string.Concat(line.Runs.Select(run => run.Text))).Where(text => text.Length > 0).ToList();

        // Assert
        Assert.Equal(lines, actual);
    }

    /// <summary>
    ///     Checks that a markdown string becomes the HTML Mermaid makes of it.
    /// </summary>
    /// <param name="markdown">The markdown.</param>
    /// <param name="html">The expected HTML.</param>
    [Theory]
    [InlineData("**Bold** and *italic* text", "<p><strong>Bold</strong> and <em>italic</em> text</p>")]
    [InlineData("Line one\nLine **two**", "<p>Line one<br/>Line <strong>two</strong></p>")]
    [InlineData("a \\*not em\\* b", "<p>a *not em* b</p>")]
    [InlineData("a <b>b</b> c", "<p>a <b>b</b> c</p>")]
    [InlineData("- item one", "- item one")]
    [InlineData("# Heading", "# Heading")]
    [InlineData("__bold__ _em_", "<p><strong>bold</strong> <em>em</em></p>")]
    [InlineData("***both*** **a *b* c**", "<p><em><strong>both</strong></em> <strong>a <em>b</em> c</strong></p>")]
    [InlineData("a * b * c", "<p>a * b * c</p>")]
    [InlineData("snake_case_word", "<p>snake_case_word</p>")]
    [InlineData("first\n\nsecond", "<p>first</p><p>second</p>")]
    public void LabelBuilder_MarkdownToHtml_Markdown_GivesMermaidHtml(string markdown, string html)
    {
        // Act
        var result = LabelBuilder.MarkdownToHtml(markdown, autoWrap: true);

        // Assert
        Assert.Equal(html, result);
    }

    /// <summary>
    ///     Checks that markdown without auto-wrap keeps its spaces as no-break spaces.
    /// </summary>
    [Fact]
    public void LabelBuilder_MarkdownToHtml_NoAutoWrap_UsesNoBreakSpaces()
    {
        // Act
        var result = LabelBuilder.MarkdownToHtml("a b", autoWrap: false);

        // Assert
        Assert.Equal("<p>a&nbsp;b</p>", result);
    }

    /// <summary>
    ///     Checks that markdown becomes Mermaid's lines of styled words for SVG labels (escapes are not drawn there).
    /// </summary>
    [Fact]
    public void LabelBuilder_MarkdownToLines_StyledText_GivesStyledWords()
    {
        // Act
        var lines = LabelBuilder.MarkdownToLines("**Bold** and *it*\nnext \\*x");

        // Assert
        Assert.Equal(2, lines.Count);
        Assert.Equal(
            [("Bold", LabelBuilder.WordType.Strong), ("and", LabelBuilder.WordType.Normal), ("it", LabelBuilder.WordType.Em)],
            lines[0]);
        Assert.Equal([("next", LabelBuilder.WordType.Normal), ("x", LabelBuilder.WordType.Normal)], lines[1]);
    }

    /// <summary>
    ///     Checks that a plain string becomes a paragraph whose new lines are line breaks, and an empty one nothing.
    /// </summary>
    [Fact]
    public void LabelBuilder_NonMarkdownToHtml_PlainText_GivesParagraph()
    {
        // Act
        var lines = LabelBuilder.NonMarkdownToHtml("one\\ntwo\nthree");
        var empty = LabelBuilder.NonMarkdownToHtml(string.Empty);

        // Assert
        Assert.Equal("<p>one<br />two<br />three</p>", lines);
        Assert.Empty(empty);
    }

    /// <summary>
    ///     Checks that a plain string becomes lines of words with the tags kept as words.
    /// </summary>
    [Fact]
    public void LabelBuilder_NonMarkdownToLines_TagsAndBreaks_SplitAsMermaid()
    {
        // Act
        var lines = LabelBuilder.NonMarkdownToLines("<b>bold</b> text<BR/>two  words");

        // Assert
        Assert.Equal(2, lines.Count);
        Assert.Equal(["<b>", "bold", "</b>", "text"], lines[0].Select(word => word.Content));
        Assert.Equal(["two", "words"], lines[1].Select(word => word.Content));
    }

    /// <summary>
    ///     Checks <c>ts-dedent</c>'s rules: the common indentation goes, the text is trimmed and <c>\n</c> becomes a new
    ///     line.
    /// </summary>
    [Fact]
    public void LabelBuilder_Dedent_IndentedLines_RemovesCommonIndentation()
    {
        // Act
        var result = LabelBuilder.Dedent("  first\n    second\n    third\\nfourth\n  ");

        // Assert
        Assert.Equal("first\nsecond\nthird\nfourth", result);
    }

    /// <summary>
    ///     Checks that Mermaid's entity placeholders are decoded.
    /// </summary>
    [Fact]
    public void LabelBuilder_DecodeEntities_Placeholders_BecomeReferences()
    {
        // Act
        var result = LabelBuilder.DecodeEntities("a \ufb02\u00b0quot\u00b6\u00df b \ufb02\u00b0\u00b035\u00b6\u00df");

        // Assert
        Assert.Equal("a &quot; b &#35;", result);
    }

    /// <summary>
    ///     Checks the detection of Font Awesome icons in labels, as Mermaid's expression finds them.
    /// </summary>
    /// <param name="text">The label.</param>
    /// <param name="expected">Whether it holds an icon.</param>
    [Theory]
    [InlineData("fa:fa-car Car", true)]
    [InlineData("fab:fa-github", true)]
    [InlineData("see fas:fa-x-y here", true)]
    [InlineData("fa:fa-", false)]
    [InlineData("fax:fa-car", false)]
    [InlineData("fa:car", false)]
    [InlineData("plain text", false)]
    [InlineData(null, false)]
    public void LabelBuilder_ContainsFontAwesome_Label_FindsIcons(string? text, bool expected)
    {
        // Act
        var result = LabelBuilder.ContainsFontAwesome(text);

        // Assert
        Assert.Equal(expected, result);
    }

    /// <summary>
    ///     Checks that an HTML label's characters are decoded and measured, one line of 24 pixels.
    /// </summary>
    [Fact]
    public void LabelBuilder_Build_HtmlLabelWithReferences_DecodesThem()
    {
        // Arrange
        var builder = NewBuilder(out _);

        // Act
        var label = builder.Build(new LabelRequest("a &amp; b &lt; c", Font));

        // Assert
        Assert.True(label.IsHtml);
        Assert.Equal(24, label.Height);
        Assert.Equal("a & b < c", string.Concat(label.Lines[0].Runs.Select(run => run.Text)));
        Assert.Equal(0, label.OffsetX);
    }

    /// <summary>
    ///     Checks that an HTML label at least as wide as the wrapping width is laid out in a box of exactly that width with
    ///     its lines centered.
    /// </summary>
    [Fact]
    public void LabelBuilder_Build_HtmlLabelWiderThanWrappingWidth_WrapsAtWidth()
    {
        // Arrange
        var builder = NewBuilder(out _);

        // Act
        var label = builder.Build(new LabelRequest("The quick brown fox jumps over the lazy dog and keeps on running far away", Font));

        // Assert
        Assert.Equal(200, label.Width);
        Assert.Equal(72, label.Height);
        Assert.All(label.Lines, line => Assert.True(line.Width <= 200));
        Assert.All(label.Lines, line => Assert.Equal((200 - line.Width) / 2, line.X, 6));
    }

    /// <summary>
    ///     Checks that a word longer than the wrapping width widens the box to the word (the browser's min-content
    ///     width), breaking after a hyphen.
    /// </summary>
    [Fact]
    public void LabelBuilder_Build_HtmlLabelWithLongWord_WidensToTheWord()
    {
        // Arrange
        var builder = NewBuilder(out _);

        // Act
        var label = builder.Build(new LabelRequest("Supercalifragilisticexpialidocious-and-even-longer-word-here", Font));

        // Assert
        Assert.True(label.Width > 200);
        Assert.Equal(2, label.Lines.Count);
        Assert.Equal("Supercalifragilisticexpialidocious-", label.Lines[0].Runs[0].Text);
    }

    /// <summary>
    ///     Checks that unsupported HTML elements are dropped with their text kept and reported once each.
    /// </summary>
    [Fact]
    public void LabelBuilder_Build_UnsupportedElement_ReportsAndKeepsText()
    {
        // Arrange
        var builder = NewBuilder(out var sink);
        var warnings = new List<MermaidDiagnostic>();

        // Act
        var label = builder.Build(new LabelRequest("<s>struck</s> and <s>again</s>", Font) { Location = new MermaidLocation("f.mmd", 2, 3) });
        sink.Deliver(warnings.Add, null);

        // Assert
        Assert.Equal("struck and again", string.Concat(label.Lines[0].Runs.Select(run => run.Text)));
        var warning = Assert.Single(warnings);
        Assert.Equal(MermaidDiagnosticCodes.HtmlTagIgnored, warning.Code);
        Assert.Equal(new MermaidLocation("f.mmd", 2, 3), warning.Location);
    }

    /// <summary>
    ///     Checks that bold, italic and a styled span change the runs' fonts and colors.
    /// </summary>
    [Fact]
    public void LabelBuilder_Build_StyledElements_StyleTheRuns()
    {
        // Arrange
        var builder = NewBuilder(out _);

        // Act
        var label = builder.Build(new LabelRequest("<b>b</b><i>i</i><span style=\"color:red;font-size:20px\">s</span>", Font));

        // Assert
        var runs = label.Lines[0].Runs;
        Assert.True(runs[0].Font.Bold);
        Assert.True(runs[1].Font.Italic);
        Assert.Equal(new Rgba32(255, 0, 0, 255), runs[2].Color);
        Assert.Equal(20, runs[2].Font.Size);
        Assert.Equal(30, label.Height);
    }

    /// <summary>
    ///     Checks the regression that <c>&lt;u&gt;</c> and <c>&lt;ins&gt;</c>, which Chrome underlines and DOMPurify keeps,
    ///     underline their runs without a report, on one line and after wrapping, and that the scene text keeps the underline.
    /// </summary>
    [Fact]
    public void LabelBuilder_Build_UnderlineElements_UnderlineTheRuns()
    {
        // Arrange
        var builder = NewBuilder(out var sink);
        const string Wrapped = "<u>The quick brown fox jumps over</u> the lazy dog and keeps on running <ins>far away</ins>";

        // Act
        var label = builder.Build(new LabelRequest("<u>under</u> plain <ins>inserted</ins>", Font));
        var wrapped = builder.Build(new LabelRequest(Wrapped, Font));
        var items = label.ToScene(0, 0, "label", "n0", default);

        // Assert: the underlined runs are those of the two elements, and nothing is reported
        Assert.Equal(["under|True", " plain |False", "inserted|True"], label.Lines[0].Runs.Select(run => $"{run.Text}|{run.Underline}"));
        Assert.True(wrapped.Lines.Count > 1);
        var wrappedRuns = wrapped.Lines.SelectMany(line => line.Runs).ToList();
        Assert.StartsWith("The quick brown fox", wrappedRuns[0].Text, StringComparison.Ordinal);
        Assert.True(wrappedRuns[0].Underline);
        Assert.Contains(wrappedRuns, run => run.Text.Contains("lazy dog", StringComparison.Ordinal) && !run.Underline);
        Assert.Contains(wrappedRuns, run => run.Text.Contains("far away", StringComparison.Ordinal) && run.Underline);
        var text = Assert.IsType<SceneText>(Assert.Single(items));
        Assert.Equal([true, false, true], text.Runs.Select(run => run.Underline));
        Assert.Equal(0, sink.Count);
    }

    /// <summary>
    ///     Checks that an icon name is removed from an HTML label without a report (the model reports icons).
    /// </summary>
    [Fact]
    public void LabelBuilder_Build_HtmlIcon_IsRemovedSilently()
    {
        // Arrange
        var builder = NewBuilder(out var sink);

        // Act
        var label = builder.Build(new LabelRequest("fa:fa-car Car", Font));

        // Assert
        Assert.Equal("Car", string.Concat(label.Lines[0].Runs.Select(run => run.Text)));
        Assert.Equal(0, sink.Count);
    }

    /// <summary>
    ///     Checks that an empty label measures nothing.
    /// </summary>
    /// <param name="html">Whether the label is an HTML label.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void LabelBuilder_Build_EmptyLabel_HasEmptyBox(bool html)
    {
        // Arrange
        var builder = NewBuilder(out _);

        // Act
        var label = builder.Build(new LabelRequest(string.Empty, Font) { HtmlLabels = html });

        // Assert
        Assert.Equal(new SceneRect(0, 0, 0, 0), label.Box);
        Assert.DoesNotContain(label.Lines, line => line.Runs.Count > 0);
    }

    /// <summary>
    ///     Checks that a label font names the face by its weight: Montserrat (Light 300, Regular, Bold, ExtraBold 800) resolves to the
    ///     face of the weight, or the nearest weight by CSS when it has none, and the two-weight overload is 400 and 700.
    /// </summary>
    /// <param name="weight">The weight.</param>
    /// <param name="face">The Montserrat face.</param>
    [Theory]
    [InlineData(100, "Light")]
    [InlineData(300, "Light")]
    [InlineData(400, "Regular")]
    [InlineData(500, "Regular")]
    [InlineData(600, "Bold")]
    [InlineData(700, "Bold")]
    [InlineData(800, "ExtraBold")]
    [InlineData(900, "ExtraBold")]
    public void LabelBuilder_Face_MontserratWeight_ResolvesTheFaceOfTheWeight(int weight, string face)
    {
        // Arrange
        var builder = NewBuilder(out _);
        var expected = TrueTypeFont.Load(face switch
        {
            "Light" => MontserratFonts.Light,
            "Regular" => MontserratFonts.Regular,
            "Bold" => MontserratFonts.Bold,
            _ => MontserratFonts.ExtraBold,
        });

        // Act and assert: the weight resolves to the face (the same cached font), and the flags are 700 and 400
        Assert.Same(expected, builder.Face("Montserrat", weight, false));
        Assert.Same(builder.Face("Montserrat", 700, false), builder.Face("Montserrat", true, false));
        Assert.Same(builder.Face("Montserrat", 400, false), builder.Face("Montserrat", false, false));
        Assert.Same(builder.Face("sans-serif", 700, false), builder.Face("sans-serif", true, false));
        Assert.Equal(weight >= 600, new SceneFont("Montserrat", 12, weight, false).Bold);
        Assert.Equal(700, new SceneFont("Montserrat", 12, true, false).Weight);
        Assert.Equal(400, new LabelFont("Montserrat", 12, false, false, new Rgba32(0, 0, 0, 255)).Weight);
    }

    /// <summary>
    ///     Checks that the weight of a label style is measured with the face of the weight: a span of <c>font-weight:300</c> and
    ///     <c>800</c> in Montserrat is as wide as the text in the Light and ExtraBold face, <c>bolder</c> and <c>lighter</c> are
    ///     relative to the weight around the span, and <c>&lt;b&gt;</c> is <c>bolder</c> of the weight around it.
    /// </summary>
    [Fact]
    public void LabelBuilder_Build_HtmlWeights_MeasureTheFaceOfTheWeight()
    {
        // Arrange
        const string Word = "Hamburg";
        var builder = NewBuilder(out _);
        var montserrat = new LabelFont("Montserrat", 20, false, false, new Rgba32(51, 51, 51, 255));
        double Width(FontFace face) => TextRenderer.MeasureText(Word, TrueTypeFont.Load(face), 20).Width;
        (int Weight, double Width) Measure(string html, LabelFont? font = null)
        {
            var run = builder.Build(new LabelRequest(html, font ?? montserrat) { Width = double.PositiveInfinity }).Lines[0].Runs[0];
            return (run.Font.Weight, builder.Advance(Word, run.Font));
        }

        // Act and assert: a span of a weight is that weight, measured with its face
        Assert.Equal((300, Width(MontserratFonts.Light)), Measure($"<span style=\"font-weight:300\">{Word}</span>"));
        Assert.Equal((800, Width(MontserratFonts.ExtraBold)), Measure($"<span style=\"font-weight: 800\">{Word}</span>"));
        Assert.Equal((400, Width(MontserratFonts.Regular)), Measure(Word));
        Assert.Equal((700, Width(MontserratFonts.Bold)), Measure($"<span style=\"font-weight:bold\">{Word}</span>"));

        // Act and assert: bolder and lighter are relative to the weight around them
        Assert.Equal((700, Width(MontserratFonts.Bold)), Measure($"<b>{Word}</b>"));
        Assert.Equal((900, Width(MontserratFonts.ExtraBold)), Measure($"<b><strong>{Word}</strong></b>"));
        Assert.Equal((400, Width(MontserratFonts.Regular)), Measure($"<b>{Word}</b>", montserrat with { Weight = 300 }));
        Assert.Equal((900, Width(MontserratFonts.ExtraBold)), Measure($"<span style=\"font-weight:bolder\">{Word}</span>", montserrat with { Weight = 700 }));
        Assert.Equal((400, Width(MontserratFonts.Regular)), Measure($"<span style=\"font-weight:lighter\">{Word}</span>", montserrat with { Weight = 700 }));
        Assert.Equal((100, Width(MontserratFonts.Light)), Measure($"<span style=\"font-weight:lighter\">{Word}</span>"));
        Assert.Equal((400, Width(MontserratFonts.Regular)), Measure($"<b><span style=\"font-weight:lighter\">{Word}</span></b>"));

        // Act and assert: the widths of the four faces differ, so the equalities above prove the face
        Assert.Equal(4, new[] { MontserratFonts.Light, MontserratFonts.Regular, MontserratFonts.Bold, MontserratFonts.ExtraBold }.Select(Width).Distinct().Count());
    }

    /// <summary>
    ///     Checks that an SVG label that inherits the weight of its font (a class box's name) takes that weight, not only bold: a font
    ///     of weight 300 is drawn and measured in the Light face, and a strong word is bold.
    /// </summary>
    [Fact]
    public void LabelBuilder_Build_SvgInheritsWeight_TakesTheWeightOfTheFont()
    {
        // Arrange
        var builder = NewBuilder(out _);
        var light = new LabelFont("Montserrat", 16, 300, false, new Rgba32(51, 51, 51, 255));

        // Act
        var inherited = builder.Build(new LabelRequest("Name", light) { HtmlLabels = false, SvgInheritsWeight = true, CenterSvgText = false });
        var plain = builder.Build(new LabelRequest("Name", light) { HtmlLabels = false, CenterSvgText = false });
        var strong = builder.Build(new LabelRequest("**Name**", light) { HtmlLabels = false, Markdown = true, SvgInheritsWeight = true, CenterSvgText = false });

        // Assert: 300 where the font is inherited, the initial 400 where it is not, and bold for a strong word
        Assert.Equal(300, inherited.Lines[0].Runs[0].Font.Weight);
        Assert.Equal(400, plain.Lines[0].Runs[0].Font.Weight);
        Assert.Equal(700, strong.Lines[0].Runs[0].Font.Weight);
        Assert.Equal(TextRenderer.MeasureText("Name", TrueTypeFont.Load(MontserratFonts.Light), 16).Width, builder.Advance("Name", inherited.Lines[0].Runs[0].Font));
        Assert.True(strong.Lines[0].Width > inherited.Lines[0].Width);
    }

    /// <summary>
    ///     Checks that an SVG label that inherits the weight of its font takes the weight of the font only when asked (a class box's name), and is otherwise
    ///     drawn in the weight of its markdown.
    /// </summary>
    [Fact]
    public void LabelBuilder_Build_SvgInheritsWeight_DrawsTheLabelBold()
    {
        // Arrange
        var builder = NewBuilder(out _);
        var bold = Font with { Weight = SceneFont.BoldWeight };

        // Act
        var inherited = builder.Build(new LabelRequest("Name", bold) { HtmlLabels = false, SvgInheritsWeight = true, CenterSvgText = false });
        var plain = builder.Build(new LabelRequest("Name", bold) { HtmlLabels = false, CenterSvgText = false });

        // Assert
        Assert.True(inherited.Lines[0].Runs[0].Font.Bold);
        Assert.False(plain.Lines[0].Runs[0].Font.Bold);
        Assert.True(inherited.Lines[0].Width > plain.Lines[0].Width);
        Assert.Equal(0, inherited.Lines[0].X);
    }

    /// <summary>
    ///     Checks the SVG label rules: lines 1.1 em apart from one em below the origin, centered on x 0, the box from the
    ///     rounded ascent to the rounded descent, and tags drawn as text.
    /// </summary>
    [Fact]
    public void LabelBuilder_Build_SvgLabel_FollowsTspanRules()
    {
        // Arrange
        var builder = NewBuilder(out _);

        // Act
        var label = builder.Build(new LabelRequest("one<br>two", Font) { HtmlLabels = false });

        // Assert
        Assert.False(label.IsHtml);
        Assert.Equal(2, label.Lines.Count);
        Assert.Equal(16, label.Lines[0].Baseline, 6);
        Assert.Equal(16 + 17.6, label.Lines[1].Baseline, 6);
        Assert.Equal(-label.Lines[0].Width / 2, label.Lines[0].X, 6);
        Assert.Equal(2, label.Box.Y, 6);
        Assert.Equal(17.6 + 17, label.Box.Height, 6);
        Assert.Equal(label.Box.X, label.OffsetX);
    }

    /// <summary>
    ///     Checks that an SVG label splits a word wider than the wrapping width at characters.
    /// </summary>
    [Fact]
    public void LabelBuilder_Build_SvgLabelWithLongWord_SplitsAtCharacters()
    {
        // Arrange
        var builder = NewBuilder(out _);

        // Act
        var label = builder.Build(new LabelRequest("Supercalifragilisticexpialidocious", Font) { HtmlLabels = false, Width = 100 });

        // Assert
        Assert.True(label.Lines.Count >= 2);
        Assert.All(label.Lines, line => Assert.True(line.Width <= 100));
        Assert.Equal("Supercalifragilisticexpialidocious", string.Concat(label.Lines.SelectMany(line => line.Runs).Select(run => run.Text)));
    }

    /// <summary>
    ///     Checks that a background grows an SVG label's box by two pixels on every side.
    /// </summary>
    [Fact]
    public void LabelBuilder_Build_SvgLabelWithBackground_GrowsTheBox()
    {
        // Arrange
        var builder = NewBuilder(out _);
        var request = new LabelRequest("Pic", Font) { HtmlLabels = false };

        // Act
        var plain = builder.Build(request);
        var background = builder.Build(request with { AddBackground = true });

        // Assert
        Assert.Equal(plain.Box.X - 2, background.Box.X, 6);
        Assert.Equal(plain.Box.Width + 4, background.Box.Width, 6);
        Assert.Equal(plain.Box.Height + 4, background.Box.Height, 6);
    }

    /// <summary>
    ///     Checks that a character no font of the standard chain has is reported once for the label, located.
    /// </summary>
    [Fact]
    public void LabelBuilder_Build_MissingGlyph_ReportsOnce()
    {
        // Arrange
        var builder = NewBuilder(out var sink);
        var warnings = new List<MermaidDiagnostic>();

        // Act
        builder.Build(new LabelRequest("a \U000F0000 b \U000F0000", Font) { Location = new MermaidLocation(null, 4, 1) });
        sink.Deliver(warnings.Add, null);

        // Assert
        var warning = Assert.Single(warnings);
        Assert.Equal(MermaidDiagnosticCodes.TextMissingGlyph, warning.Code);
        Assert.Contains("U+F0000", warning.Message, StringComparison.Ordinal);
        Assert.Equal(4, warning.Location.Line);
    }

    /// <summary>
    ///     Checks that a family list that names Noto Sans measures with the real Noto Sans, not with Liberation Sans, and
    ///     that an emoji, which the standard chain covers, is not reported as a missing glyph.
    /// </summary>
    [Fact]
    public void LabelBuilder_Face_NotoSansAndEmoji_UseTheStandardChain()
    {
        // Arrange
        var builder = NewBuilder(out var sink);
        var warnings = new List<MermaidDiagnostic>();

        // Act
        var noto = builder.Face("Noto Sans", false, false);
        var liberation = builder.Face("sans-serif", false, false);
        builder.Build(new LabelRequest("a \U0001F600 b", Font));
        sink.Deliver(warnings.Add, null);

        // Assert
        Assert.NotSame(liberation, noto);
        Assert.Empty(warnings);
    }

    /// <summary>
    ///     Checks that a picture alone in an HTML label is five times the font size wide with the aspect ratio of its
    ///     natural size, and is part of the label's scene.
    /// </summary>
    [Fact]
    public void LabelBuilder_Build_LoneImage_IsFiveEmWide()
    {
        // Arrange
        var sink = new MermaidReportSink(100, false);
        var images = new NodeImages(new FixedResolver(40, 30), 10, sink);
        var builder = new LabelBuilder(ScenePainter.CreateFontResolver(), sink, images);

        // Act
        var label = builder.Build(new LabelRequest("<img src='pic.png'>", Font));
        var items = label.ToScene(0, 0, "label", null, default);

        // Assert
        var image = Assert.Single(label.Images);
        Assert.Equal(new SceneRect(0, 0, 80, 60), image.Box);
        Assert.Equal(new SceneRect(0, 0, 80, 60), label.Box);
        Assert.Equal("pic.png", Assert.IsType<SceneImage>(Assert.Single(items)).Href);
    }

    /// <summary>
    ///     Checks that the text of an HTML label is drawn on its baselines as scene text.
    /// </summary>
    [Fact]
    public void LabelBuilder_ToScene_HtmlLabel_GivesTextLines()
    {
        // Arrange
        var builder = NewBuilder(out _);
        var label = builder.Build(new LabelRequest("one<br>two", Font));

        // Act
        var items = label.ToScene(10, 20, "label", "n0", default);

        // Assert
        Assert.Equal(2, items.Count);
        var first = Assert.IsType<SceneText>(items[0]);
        Assert.Equal(20 + 17, first.Baseline, 6);
        Assert.Equal("n0", first.Id);
        Assert.Equal("one", first.Runs[0].Text);
    }


    /// <summary>
    ///     Creates a builder with a sink and no pictures.
    /// </summary>
    /// <param name="sink">Receives the sink.</param>
    /// <returns>The builder.</returns>
    private static LabelBuilder NewBuilder(out MermaidReportSink sink)
    {
        sink = new MermaidReportSink(100, false);
        return new LabelBuilder(ScenePainter.CreateFontResolver(), sink, null);
    }

    /// <summary>
    ///     Validates Mermaid's <c>parseFontSize</c> of a number: pixels.
    /// </summary>
    /// <param name="size">The configured number.</param>
    /// <param name="css">The expected CSS size.</param>
    [Theory]
    [InlineData(16, "16px")]
    [InlineData(14.5, "14.5px")]
    public void LabelBuilder_ParseFontSize_Number_IsPixels(double size, string css)
    {
        // Act
        var parsed = LabelBuilder.ParseFontSize(ConfigScalar.FromNumber(size));

        // Assert
        Assert.Equal(((double?)size, css), parsed);
    }

    /// <summary>
    ///     Validates Mermaid's <c>parseFontSize</c> of a string: the <c>parseInt</c> value, and the string as the CSS size
    ///     (with <c>px</c> added when it is that integer alone).
    /// </summary>
    /// <param name="text">The configured string.</param>
    /// <param name="number">The expected number, or null.</param>
    /// <param name="css">The expected CSS size, or null.</param>
    [Theory]
    [InlineData("16", 16.0, "16px")]
    [InlineData("14px", 14.0, "14px")]
    [InlineData("1.5em", 1.0, "1.5em")]
    [InlineData("14.5", 14.0, "14.5")]
    [InlineData(" 12", 12.0, " 12")]
    [InlineData("-3", -3.0, "-3px")]
    [InlineData("abc", null, null)]
    public void LabelBuilder_ParseFontSize_Text_FollowsParseInt(string text, double? number, string? css)
    {
        // Act
        var parsed = LabelBuilder.ParseFontSize(ConfigScalar.FromText(text));

        // Assert
        Assert.Equal((number, css), parsed);
    }

    /// <summary>
    ///     Validates the pixel size the browser gives the inline CSS font size of an SVG text: a length with a unit, a
    ///     number without a unit as pixels (as Chrome reads it on SVG text), and the inherited 16 pixels for what it
    ///     refuses (a negative or malformed size, a number ending in a decimal point, no size).
    /// </summary>
    /// <param name="css">The CSS size, or null.</param>
    /// <param name="expected">The expected pixels.</param>
    [Theory]
    [InlineData("16px", 16)]
    [InlineData("1.5em", 24)]
    [InlineData("12pt", 16)]
    [InlineData("14.5", 14.5)]
    [InlineData("18", 18)]
    [InlineData(" +18 ", 18)]
    [InlineData(".5", 0.5)]
    [InlineData("1e1", 10)]
    [InlineData("0", 0)]
    [InlineData("18.", 16)]
    [InlineData("-3", 16)]
    [InlineData("abc", 16)]
    [InlineData(null, 16)]
    public void LabelBuilder_FontPixels_CssSize_GivesBrowserPixels(string? css, double expected)
    {
        // Act
        var pixels = LabelBuilder.FontPixels(css);

        // Assert
        Assert.Equal(expected, pixels, 9);
    }

    /// <summary>
    ///     Validates Mermaid's <c>splitBreaks</c>: <c>&lt;br&gt;</c> tags in any case with spaces and a slash, empty lines
    ///     kept, and a malformed tag left in the text.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="expected">The expected lines joined by <c>|</c>.</param>
    [Theory]
    [InlineData("a<br>b<BR/>c<br  />d", "a|b|c|d")]
    [InlineData("", "")]
    [InlineData("a<br/><br/>b", "a||b")]
    [InlineData("<br>", "|")]
    [InlineData("a<br/ >b", "a<br/ >b")]
    public void LabelBuilder_SplitBreaks_SplitsAtBreakTags(string text, string expected)
    {
        // Act
        var lines = LabelBuilder.SplitBreaks(text);

        // Assert
        Assert.Equal(expected, string.Join("|", lines));
    }

    /// <summary>
    ///     Validates that a text measures as its SVG text box rounded to whole pixels: the getBBox width and the rounded
    ///     ascent plus descent of Liberation Sans at 16 pixels (14 + 3).
    /// </summary>
    [Fact]
    public void LabelBuilder_CalculateTextDimensions_OneLine_IsRoundedSvgBox()
    {
        // Arrange
        var builder = NewBuilder(out _);
        var svg = builder.Build(new LabelRequest("Hello world", Font) { HtmlLabels = false, Prepare = false, CenterSvgText = false, Width = double.PositiveInfinity });

        // Act
        var dimensions = builder.CalculateTextDimensions("Hello world", SequenceFont);

        // Assert
        Assert.Equal(new TextDimensions(Math.Floor(svg.Width + 0.5), 17, 17), dimensions);
        Assert.Equal(default, builder.CalculateTextDimensions(string.Empty, SequenceFont));
    }

    /// <summary>
    ///     Validates the horizontal box of an SVG text line: the advance, grown to the rasterizer's boxes of the first and
    ///     last glyphs as the reference's <c>getBBox</c> gives them (an <c>A</c> reaches one pixel left of the start, a
    ///     <c>k</c> one pixel past the advance, a final <c>f</c> to the next whole pixel of its own advance).
    /// </summary>
    [Fact]
    public void LabelBuilder_SvgLineExtent_GlyphBoxesAtTheEnds_GrowTheAdvance()
    {
        // Arrange
        var builder = NewBuilder(out _);
        var font = new SceneFont(MermaidConfigResolver.DefaultFontFamily, 16, false, false);

        // Act
        var (asyncAdvance, asyncLeft, asyncRight) = builder.SvgLineExtent("Async to itself", font);
        var (dockAdvance, dockLeft, dockRight) = builder.SvgLineExtent("Dock", font);
        var empty = builder.SvgLineExtent(string.Empty, font);

        // Assert: the widths of the reference boxes (100.258 and 37.453)
        Assert.Equal(-1, asyncLeft);
        Assert.Equal(100.258, asyncRight - asyncLeft, 0.02);
        Assert.Equal(asyncAdvance + 0.555, asyncRight, 0.02);
        Assert.Equal((0.0, dockAdvance + 1), (dockLeft, dockRight));
        Assert.Equal((0.0, 0.0, 0.0), empty);
    }

    /// <summary>
    ///     Validates that a run of SVG text advances on Chrome's grid of a 64th of a pixel: the exact advance is rounded
    ///     up to the grid, so an SVG label whose words are runs of their own is wider than one run of the same text (the
    ///     reference's <c>waiting for the bank</c> at 16 pixels: 140.766 as word runs, 140.75 as one run), and an advance on
    ///     the grid stays.
    /// </summary>
    [Fact]
    public void LabelBuilder_SvgRunAdvance_RoundsUpToTheLayoutUnit()
    {
        // Arrange
        var builder = NewBuilder(out _);
        var font = new SceneFont(MermaidConfigResolver.DefaultFontFamily, 16, false, false);
        var request = new LabelRequest("waiting for the bank", Font) { HtmlLabels = false, Markdown = true, Width = double.PositiveInfinity, CenterSvgText = false };

        // Act
        var words = builder.Build(request);
        var (_, left, right) = builder.SvgLineExtent("waiting for the bank", font);

        // Assert
        Assert.Equal(3188.0 / 64, LabelBuilder.SvgRunAdvance(3187.5 / 64), 9);
        Assert.Equal(1.5, LabelBuilder.SvgRunAdvance(1.5), 9);
        Assert.Equal(140.765625, words.Width, 3);
        Assert.Equal(140.75, right - left, 3);
    }

    /// <summary>
    ///     Validates the background rectangle of an SVG label whose own font size differs from the size it inherits (an
    ///     entity relationship label of 14 pixels in a 16 pixel diagram): Mermaid measures the text before the label takes
    ///     its own size, so the rectangle is the box of the text in the inherited size grown by the padding, while the
    ///     text is drawn in its own size; with the same size the rectangle is the drawn text's box grown by the padding.
    /// </summary>
    [Fact]
    public void LabelBuilder_Build_SvgBackgroundInAnInheritedSize_IsMeasuredInThatSize()
    {
        // Arrange
        var builder = NewBuilder(out _);
        var small = Font with { Size = 14 };
        var request = new LabelRequest("has", small) { HtmlLabels = false, AddBackground = true, Prepare = false, CenterSvgText = true, Width = double.PositiveInfinity };

        // Act
        var inherited = builder.Build(request with { RootFontSize = 16 });
        var own = builder.Build(request with { RootFontSize = 14 });
        var large = builder.Build(request with { Font = Font, RootFontSize = 16 });

        // Assert
        Assert.Equal(own.Lines[0].Box, inherited.Lines[0].Box);
        Assert.Equal(14, inherited.Lines[0].Runs[0].Font.Size);
        var pad = LabelBuilder.SvgBackgroundPadding;
        var text = own.Lines[0].Box;
        Assert.Equal(new SceneRect(text.X - pad, text.Y - pad, text.Width + (2 * pad), text.Height + (2 * pad)), own.Box);
        Assert.Equal(large.Box.Width, inherited.Box.Width, 9);
        Assert.Equal(large.Box.Height, inherited.Box.Height, 9);
        Assert.True(inherited.Box.Height > own.Box.Height);
    }

    /// <summary>
    ///     Validates the x-height: the top of Liberation Sans's <c>x</c>, 1082 units of 2048, and zero for a size that
    ///     draws nothing.
    /// </summary>
    [Fact]
    public void LabelBuilder_XHeight_IsTheTopOfTheX()
    {
        // Arrange
        var builder = NewBuilder(out _);

        // Act
        var regular = builder.XHeight(new SceneFont(MermaidConfigResolver.DefaultFontFamily, 16, false, false));
        var none = builder.XHeight(new SceneFont(MermaidConfigResolver.DefaultFontFamily, 0, false, false));

        // Assert
        Assert.Equal(1082.0 / 2048 * 16, regular, 0.01);
        Assert.Equal(0, none);
    }

    /// <summary>
    ///     Validates that the lines of a text are measured apart: the widest line's width and the sum of the line heights,
    ///     with an empty line as tall as the others.
    /// </summary>
    [Fact]
    public void LabelBuilder_CalculateTextDimensions_Lines_WidestAndSummed()
    {
        // Arrange
        var builder = NewBuilder(out _);

        // Act
        var lines = builder.CalculateTextDimensions("a<br>wide line<br/>", SequenceFont);
        var wide = builder.CalculateTextDimensions("wide line", SequenceFont);
        var bold = builder.CalculateTextDimensions("wide line", SequenceFont with { Weight = ConfigScalar.FromText("bold") });

        // Assert
        Assert.Equal(new TextDimensions(wide.Width, 51, 17), lines);
        Assert.True(bold.Width > wide.Width);
    }

    /// <summary>
    ///     Validates that a text of font size zero fails as Mermaid's render does, and that measuring charges the meter.
    /// </summary>
    [Fact]
    public void LabelBuilder_CalculateTextDimensions_ZeroSizeAndMeter_FailAndCharge()
    {
        // Arrange
        var builder = NewBuilder(out _);
        builder.Meter = new MermaidLayoutWorkMeter(100, default, TestContext.Current.CancellationToken);

        // Act
        builder.CalculateTextDimensions("abc", SequenceFont);
        var ex = Assert.Throws<MermaidRenderException>(() => builder.CalculateTextDimensions("abc", SequenceFont with { Size = ConfigScalar.FromNumber(0) }));

        // Assert
        Assert.Equal(MermaidDiagnosticCodes.RenderFailed, ex.Code);
        Assert.Equal(8, builder.Meter.Used);
    }

    /// <summary>
    ///     Validates that <c>wrapLabel</c> keeps a label that fits, and breaks one at the words where the next word would
    ///     reach the width.
    /// </summary>
    [Fact]
    public void LabelBuilder_WrapLabel_Words_BreakBeforeWidth()
    {
        // Arrange: a width that holds two words of "abc" but not three
        var builder = NewBuilder(out _);
        var word = builder.CalculateTextWidth("abc", SequenceFont);
        var spaced = builder.CalculateTextWidth("abc ", SequenceFont);
        var width = word + spaced + 1;

        // Act
        var fits = builder.WrapLabel("abc abc", 1000, SequenceFont);
        var wrapped = builder.WrapLabel("abc  abc abc abc", width, SequenceFont);
        var joined = builder.WrapLabel("abc abc abc", width, SequenceFont, " / ");

        // Assert
        Assert.Equal("abc abc", fits);
        Assert.Equal("abc abc<br/>abc abc", wrapped);
        Assert.Equal("abc abc / abc", joined);
        Assert.Equal(string.Empty, builder.WrapLabel(string.Empty, width, SequenceFont));
    }

    /// <summary>
    ///     Validates that a word wider than the width is hyphenated where a line reaches the width, without a hyphen after
    ///     the word's last character.
    /// </summary>
    [Fact]
    public void LabelBuilder_WrapLabel_LongWord_Hyphenated()
    {
        // Arrange: a width that "mmmm" reaches and "mmm" does not
        var builder = NewBuilder(out _);
        var width = builder.CalculateTextWidth("mmm", SequenceFont) + 0.5;

        // Act
        var ten = builder.WrapLabel("mmmmmmmmmm", width, SequenceFont);
        var eight = builder.WrapLabel("x mmmmmmmm", width, SequenceFont);
        var (lines, remaining) = builder.BreakString("mmmmmm", width, SequenceFont);

        // Assert
        Assert.Equal("mmmm-<br/>mmmm-<br/>mm", ten);
        Assert.Equal("x<br/>mmmm-<br/>mmmm", eight);
        Assert.Equal(["mmmm-"], lines);
        Assert.Equal("mm", remaining);
    }

    /// <summary>
    ///     Validates that hyphenation splits a word at code points, never inside a surrogate pair.
    /// </summary>
    [Fact]
    public void LabelBuilder_BreakString_SurrogatePairs_KeptWhole()
    {
        // Arrange
        var builder = NewBuilder(out _);
        const string Word = "a\U0001F600b\U0001F600";

        // Act
        var (lines, remaining) = builder.BreakString(Word, 1, SequenceFont);

        // Assert: every character is its own line
        Assert.Equal(["a-", "\U0001F600-", "b-", "\U0001F600"], lines);
        Assert.Equal(string.Empty, remaining);
    }

    /// <summary>
    ///     Validates Mermaid's stateful break test: after a label with a break, the next label is tested from where that
    ///     break ended, so an earlier break is missed and the label is wrapped; the miss resets the search, and a wrapped
    ///     label is memoized.
    /// </summary>
    [Fact]
    public void LabelBuilder_WrapLabel_LineBreakRegexState_FollowsMermaid()
    {
        // Arrange
        const string First = "0123456789<br>x";
        const string Second = "ab<br>cd word";
        var builder = NewBuilder(out _);
        var width = builder.CalculateTextWidth("word ", SequenceFont) + 1;

        // Act
        var first = builder.WrapLabel(First, width, SequenceFont);
        var missed = builder.WrapLabel(Second, width, SequenceFont);
        var found = builder.WrapLabel(Second, width + 1, SequenceFont);
        var memoized = builder.WrapLabel(Second, width, SequenceFont);
        var fresh = NewBuilder(out _).WrapLabel(Second, width, SequenceFont);

        // Assert
        Assert.Equal(First, first);
        Assert.Equal("ab<br>cd<br/>word", missed);
        Assert.Equal(Second, found);
        Assert.Equal(missed, memoized);
        Assert.Equal(Second, fresh);
    }

    /// <summary>
    ///     Validates that the first measurement of a text resets Mermaid's stateful break search (its drawing replaces the
    ///     breaks with the global regex) and a repeated, memoized measurement does not.
    /// </summary>
    [Fact]
    public void LabelBuilder_CalculateTextDimensions_FirstMeasurement_ResetsLineBreakSearch()
    {
        // Arrange: a text measured once, and a label whose break leaves the search past the end of the second label
        const string First = "0123456789<br>x";
        const string Second = "ab<br>cd word";
        var builder = NewBuilder(out _);
        var width = builder.CalculateTextWidth("word ", SequenceFont) + 1;

        // Act
        builder.WrapLabel(First, width, SequenceFont);
        builder.CalculateTextWidth("word ", SequenceFont);
        var missed = builder.WrapLabel(Second, width, SequenceFont);
        builder.WrapLabel(First, width + 1, SequenceFont);
        builder.CalculateTextWidth("never measured", SequenceFont);
        var found = builder.WrapLabel(Second, width + 1, SequenceFont);

        // Assert
        Assert.Equal("ab<br>cd<br/>word", missed);
        Assert.Equal(Second, found);
    }

    /// <summary>
    ///     Validates that hyphenating a long word is metered and stops at the work limit.
    /// </summary>
    [Fact]
    public void LabelBuilder_WrapLabel_LongWord_StopsAtWorkLimit()
    {
        // Arrange
        var builder = NewBuilder(out _);
        builder.Meter = new MermaidLayoutWorkMeter(10_000, new MermaidLocation("s.mmd", 2, 3), TestContext.Current.CancellationToken);

        // Act
        var ex = Assert.Throws<MermaidRenderException>(() => builder.WrapLabel(new string('m', 1000), 1000, SequenceFont));

        // Assert
        Assert.Equal(MermaidDiagnosticCodes.LimitExceeded, ex.Code);
        Assert.Equal(new MermaidLocation("s.mmd", 2, 3), ex.Location);
    }

    /// <summary>
    ///     A resolver that gives every link a picture of one size.
    /// </summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    private sealed class FixedResolver(int width, int height) : IImageResolver
    {
        /// <inheritdoc/>
        public Surface? Resolve(string href, int pixelWidth, int pixelHeight) => new Surface(width, height);
    }
}
