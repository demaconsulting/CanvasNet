using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Svg.Model;
using DemaConsulting.CanvasNet.Svg.Serialization;

namespace DemaConsulting.CanvasNet.Svg.Tests.Serialization;

/// <summary>Unit tests for the SvgCssCascade unit: style sheet parsing, selector matching, and cascade order.</summary>
public class SvgCssCascadeTests
{
    /// <summary>The color of a red paint, for assertions.</summary>
    private static readonly SvgValue<SvgPaint> Red = SvgValue<SvgPaint>.Of(new SvgPaintColor(new Rgba32(255, 0, 0, 255)));

    /// <summary>The color of a green paint, for assertions.</summary>
    private static readonly SvgValue<SvgPaint> Green = SvgValue<SvgPaint>.Of(new SvgPaintColor(new Rgba32(0, 128, 0, 255)));

    /// <summary>The color of a blue paint, for assertions.</summary>
    private static readonly SvgValue<SvgPaint> Blue = SvgValue<SvgPaint>.Of(new SvgPaintColor(new Rgba32(0, 0, 255, 255)));

    /// <summary>Loads a body and returns the fill of the children in document order.</summary>
    /// <param name="body">The markup inside the root.</param>
    /// <returns>The fill of each top-level element.</returns>
    private static List<SvgValue<SvgPaint>> Fills(string body) =>
        SvgModelTestSupport.LoadBody(body).Root.Children.OfType<SvgElement>().Select(e => e.Style.Fill).ToList();

    /// <summary>Proves that a style sheet beats an attribute and an inline style beats a style sheet.</summary>
    [Fact]
    public void SvgCssCascade_Cascade_AttributeThenSheetThenInline()
    {
        // Arrange / Act
        var fills = Fills(
            "<style>rect { fill: blue } .x { fill: blue }</style><rect fill=\"red\"/><rect fill=\"red\" style=\"fill: green\"/><circle class=\"x\" style=\"fill: green\"/>");

        // Assert
        Assert.Equal([Blue, Green, Green], fills.ToArray());
    }

    /// <summary>Proves that higher specificity wins and equal specificity falls back to source order.</summary>
    [Fact]
    public void SvgCssCascade_Cascade_SpecificityThenSourceOrder()
    {
        // Arrange / Act
        var fills = Fills(
            "<style>#i { fill: red } .c { fill: green } rect { fill: blue } .a { fill: red } .b { fill: green }</style>"
            + "<rect id=\"i\" class=\"c\"/><rect class=\"c\"/><rect/><circle class=\"a b\"/>");

        // Assert: id beats class, class beats type, and the later of two classes wins
        Assert.Equal([Red, Green, Blue, Green], fills.ToArray());
    }

    /// <summary>Proves that style sheets after the content they style, and several style elements, both apply.</summary>
    [Fact]
    public void SvgCssCascade_Cascade_SheetAfterContentAndSeveralSheets_Apply()
    {
        // Arrange / Act
        var fills = Fills("<rect/><style>rect { fill: red }</style><style>circle { fill: green }</style><circle/>");

        // Assert
        Assert.Equal([Red, Green], fills.ToArray());
    }

    /// <summary>Proves that descendant, child, compound, universal, and list selectors match as CSS defines.</summary>
    [Fact]
    public void SvgCssCascade_Selectors_CombinatorsCompoundsAndLists_Match()
    {
        // Arrange / Act
        var document = SvgModelTestSupport.LoadBody(
            "<style>g rect { fill: red } g.o > circle { fill: green } rect.k#z { stroke: blue } ellipse, line { opacity: 0.5 } * { overflow: hidden }</style>"
            + "<g class=\"o\"><g><rect/><circle/></g><circle/></g><rect class=\"k\" id=\"z\"/><ellipse/><line/>");
        var nestedRect = (SvgRect)document.Root.Children.OfType<SvgGroup>().Single().Children.OfType<SvgGroup>().Single().Children[0];
        var nestedCircle = (SvgCircle)document.Root.Children.OfType<SvgGroup>().Single().Children.OfType<SvgGroup>().Single().Children[1];
        var directCircle = (SvgCircle)document.Root.Children.OfType<SvgGroup>().Single().Children[1];
        var topRect = (SvgRect)document.Root.Children[1];

        // Assert
        Assert.Equal(Red, nestedRect.Style.Fill);
        Assert.Equal(SvgValueKind.Unspecified, nestedCircle.Style.Fill.Kind);
        Assert.Equal(Green, directCircle.Style.Fill);
        Assert.Equal(SvgValueKind.Unspecified, topRect.Style.Fill.Kind);
        Assert.Equal(Blue, topRect.Style.Stroke);
        Assert.Equal(SvgValue<float>.Of(0.5f), ((SvgEllipse)document.Root.Children[2]).Style.Opacity);
        Assert.Equal(SvgValue<float>.Of(0.5f), ((SvgLine)document.Root.Children[3]).Style.Opacity);
        Assert.Equal(SvgValue<SvgOverflow>.Of(SvgOverflow.Hidden), topRect.Style.Overflow);
    }

    /// <summary>Proves that an unsupported selector is dropped alone while the rest of its list still applies.</summary>
    [Fact]
    public void SvgCssCascade_Selectors_Unsupported_AreDroppedIndividually()
    {
        // Arrange / Act
        var fills = Fills(
            "<style>circle, rect:hover { fill: red } rect[x] { fill: green } ellipse + rect { fill: blue } line ~ line { fill: blue }</style>"
            + "<circle/><rect x=\"1\"/><rect/>");

        // Assert: only the circle is styled
        Assert.Equal(Red, fills[0]);
        Assert.Equal(SvgValueKind.Unspecified, fills[1].Kind);
        Assert.Equal(SvgValueKind.Unspecified, fills[2].Kind);
    }

    /// <summary>Proves that at-rules, comments, important flags, and a non-CSS style type are handled as documented.</summary>
    [Fact]
    public void SvgCssCascade_Stylesheet_AtRulesCommentsImportantAndType()
    {
        // Arrange / Act
        var document = SvgModelTestSupport.LoadBody(
            "<style>@import \"x.css\"; /* note */ @media print { rect { fill: blue } } rect { fill: red !important; stroke: green ! important }</style>"
            + "<style type=\"text/x-other\">rect { opacity: 0.1 }</style><style type=\"TEXT/CSS\">rect { overflow: hidden }</style><rect/>");
        var style = ((SvgRect)document.Root.Children[0]).Style;

        // Assert
        Assert.Equal(Red, style.Fill);
        Assert.Equal(Green, style.Stroke);
        Assert.Equal(SvgValueKind.Unspecified, style.Opacity.Kind);
        Assert.Equal(SvgValue<SvgOverflow>.Of(SvgOverflow.Hidden), style.Overflow);
    }

    /// <summary>Proves that a rule without its closing brace ends the sheet and earlier rules still apply.</summary>
    [Fact]
    public void SvgCssCascade_Stylesheet_UnterminatedRule_EndsSheet()
    {
        // Arrange / Act
        var fills = Fills("<style>rect { fill: red } circle { fill: blue</style><rect/><circle/>");

        // Assert
        Assert.Equal(Red, fills[0]);
        Assert.Equal(SvgValueKind.Unspecified, fills[1].Kind);
    }

    /// <summary>
    ///     Proves that the rules after a rule without its closing brace still apply: the sheet resumes at the selector
    ///     directly before the next opening brace, as the element renderer's own parser does.
    /// </summary>
    [Fact]
    public void SvgCssCascade_Stylesheet_UnterminatedRule_ResumesAtNextSelector()
    {
        // Arrange / Act: ".broken" never closes, so it swallows the text up to the brace of "rect"
        var fills = Fills("<style>.broken { fill: red\nrect { fill: blue; }\ncircle { fill: green; }</style><rect/><circle/>");

        // Assert: both well-formed rules after the broken one apply
        Assert.Equal([Blue, Green], fills.ToArray());
    }

    /// <summary>Proves that a block nested inside a rule body belongs to that rule and does not end it early.</summary>
    [Fact]
    public void SvgCssCascade_Stylesheet_NestedBlock_EndsAtTheBalancingBrace()
    {
        // Arrange / Act: the nested block makes the declaration list "fill: red; a" plus a block, which is dropped
        var fills = Fills("<style>rect { fill: red; a { b: c } } circle { fill: green }</style><rect/><circle/>");

        // Assert: the circle rule starts after the balancing brace, not after the first closing one
        Assert.Equal(Red, fills[0]);
        Assert.Equal(Green, fills[1]);
    }

    /// <summary>Proves that the rule budget accepts its limit and rejects one more rule.</summary>
    [Fact]
    public void SvgCssCascade_Budgets_RuleCount_AcceptsLimitAndRejectsOneMore()
    {
        // Arrange
        static string Rules(int count) => string.Concat(Enumerable.Range(0, count).Select(i => $".r{i}{{opacity:0.5}}"));

        // Act
        var accepted = SvgModelTestSupport.LoadBody($"<style>{Rules(SvgLimits.MaxCssRules)}</style><rect class=\"r1999\"/>");
        var ex = Assert.Throws<InvalidDataException>(() => SvgModelTestSupport.LoadBody($"<style>{Rules(SvgLimits.MaxCssRules + 1)}</style>"));

        // Assert
        Assert.Equal(SvgValue<float>.Of(0.5f), ((SvgRect)accepted.Root.Children[0]).Style.Opacity);
        Assert.Contains("more than 2000 rules", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves that selectors and segments beyond their caps are dropped.</summary>
    [Fact]
    public void SvgCssCascade_Budgets_SelectorAndSegmentCaps_DropTheExcess()
    {
        // Arrange: 65 class selectors in one rule, and chains of 16 and 17 segments
        var list = string.Join(", ", Enumerable.Range(0, SvgLimits.MaxCssSelectorsPerRule + 1).Select(i => $".c{i}"));
        string Chain(int segments) => string.Join(" ", Enumerable.Repeat("g", segments - 1).Append("rect"));
        static string Nest(int levels) => string.Concat(Enumerable.Repeat("<g>", levels)) + "<rect/>" + string.Concat(Enumerable.Repeat("</g>", levels));

        // Act
        var listed = SvgModelTestSupport.LoadBody($"<style>{list} {{ opacity: 0.5 }}</style><rect class=\"c63\"/><rect class=\"c64\"/>");
        var sixteen = SvgModelTestSupport.LoadBody($"<style>{Chain(SvgLimits.MaxCssSegmentsPerSelector)} {{ opacity: 0.5 }}</style>{Nest(20)}");
        var seventeen = SvgModelTestSupport.LoadBody($"<style>{Chain(SvgLimits.MaxCssSegmentsPerSelector + 1)} {{ opacity: 0.5 }}</style>{Nest(20)}");

        // Assert
        Assert.Equal(SvgValueKind.Value, ((SvgRect)listed.Root.Children[0]).Style.Opacity.Kind);
        Assert.Equal(SvgValueKind.Unspecified, ((SvgRect)listed.Root.Children[1]).Style.Opacity.Kind);
        Assert.Equal(SvgValueKind.Value, SvgModelTestSupport.First<SvgRect>(sixteen.Root)!.Style.Opacity.Kind);
        Assert.Equal(SvgValueKind.Unspecified, SvgModelTestSupport.First<SvgRect>(seventeen.Root)!.Style.Opacity.Kind);
    }

    /// <summary>Proves that the cumulative matching work budget fails the load deterministically.</summary>
    [Fact]
    public void SvgCssCascade_Budgets_MatchWork_ExceededThrowsInvalidData()
    {
        // Arrange: a selector that cannot match forces a search of every ancestor combination
        var chain = "x" + string.Concat(Enumerable.Repeat(" *", SvgLimits.MaxCssSegmentsPerSelector - 1));
        var nested = string.Concat(Enumerable.Repeat("<g>", 90)) + "<rect/>" + string.Concat(Enumerable.Repeat("</g>", 90));

        // Act
        var ex = Assert.Throws<InvalidDataException>(() => SvgModelTestSupport.LoadBody($"<style>{chain} {{ opacity: 0.5 }}</style>{nested}"));

        // Assert
        Assert.Contains("selector-matching steps", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves that declaration text is split, lower-cased, trimmed, and stripped of important flags.</summary>
    [Fact]
    public void SvgCssCascade_ParseDeclarations_NormalizesAndSkipsMalformed()
    {
        // Act
        var declarations = SvgCssCascade.ParseDeclarations(
            " FILL : Red ; stroke:blue !IMPORTANT; bad; :nope; empty: ; marker-start: url(#a;b) ; /* c */ opacity: 1 ");

        // Assert
        Assert.Equal(
            [("fill", "Red"), ("stroke", "blue"), ("marker-start", "url(#a;b)"), ("opacity", "1")],
            declarations.ToArray());
    }

    /// <summary>Proves that a rule body with more declarations than the cap keeps only the first ones.</summary>
    [Fact]
    public void SvgCssCascade_ParseDeclarations_OverCap_KeepsFirstOnes()
    {
        // Arrange
        var text = string.Join(";", Enumerable.Range(0, SvgLimits.MaxCssDeclarationsPerRule + 40).Select(i => $"p{i}: {i}"));

        // Act
        var declarations = SvgCssCascade.ParseDeclarations(text);

        // Assert
        Assert.Equal(SvgLimits.MaxCssDeclarationsPerRule, declarations.Count);
        Assert.Equal("p0", declarations[0].Name);
    }
}
