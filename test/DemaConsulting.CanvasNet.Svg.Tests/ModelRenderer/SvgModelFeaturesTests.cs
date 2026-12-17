using DemaConsulting.CanvasNet.Svg.Model;
using DemaConsulting.CanvasNet.Svg.ModelRenderer;
using DemaConsulting.CanvasNet.Svg.Serialization;

namespace DemaConsulting.CanvasNet.Svg.Tests.ModelRenderer;

/// <summary>
///     Unit tests for the SvgModelFeatures unit: what the detector reports as pending in the port, the differences of meaning it reports apart, and what it lets through.
/// </summary>
public class SvgModelFeaturesTests
{
    /// <summary>The SVG namespace declaration of an inline document.</summary>
    private const string Ns = "xmlns=\"http://www.w3.org/2000/svg\"";

    /// <summary>Finds the pending features of a body inside the standard root.</summary>
    /// <param name="body">The markup inside the root.</param>
    /// <returns>The feature codes.</returns>
    private static IReadOnlyList<string> Find(string body) =>
        SvgModelFeatures.FindPending(SvgReader.Read($"<svg {Ns} viewBox=\"0 0 100 100\">{body}</svg>"));

    /// <summary>Proves that a document of ported features only has no finding.</summary>
    [Fact]
    public void SvgModelFeatures_FindPending_PortedFeaturesOnly_ReportsNothing()
    {
        // Arrange / Act: shapes, paint, a gradient, a pattern, a use of a group, a switch, units without a font, effects
        // that resolve, markers, an image, a nested svg, and dangling references
        var found = Find(
            "<defs><linearGradient id=\"g\"><stop offset=\"0\" stop-color=\"red\"/></linearGradient><g id=\"s\"><rect width=\"1\" height=\"1\"/></g>"
            + "<pattern id=\"p\" width=\"4\" height=\"4\"><rect width=\"2\" height=\"2\"/></pattern><clipPath id=\"c\"><rect width=\"5\" height=\"5\"/></clipPath>"
            + "<mask id=\"m\"><rect width=\"5\" height=\"5\" fill=\"white\"/></mask><marker id=\"k\"><path d=\"M0 0L1 1\"/></marker></defs>"
            + "<rect width=\"2em\" height=\"10mm\" fill=\"url(#g)\" stroke=\"url(#p)\" clip-path=\"url(#c)\" mask=\"url(#m)\" marker-end=\"url(#nothing)\"/>"
            + "<path d=\"M0 0L9 9\" marker-mid=\"url(#k)\"/><image href=\"x.png\" width=\"1\" height=\"1\"/><svg width=\"1\" height=\"1\"/>"
            + "<use href=\"#s\"/><switch><rect width=\"1\" height=\"1\"/></switch><mystery/>");

        // Assert
        Assert.Empty(found);
    }

    /// <summary>Proves that text, filters, and the elements that hold text are ported: none is reported.</summary>
    [Fact]
    public void SvgModelFeatures_FindPending_TextFiltersAndSkippedContent_AreNotReported()
    {
        // Arrange / Act / Assert: every element family that was pending in the earlier parts of the port
        Assert.Empty(Find("<text>a</text>"));
        Assert.Empty(Find("<g><text><tspan>a</tspan></text></g>"));
        Assert.Empty(Find("<foreignObject><p>words</p></foreignObject>"));
        Assert.Empty(Find("<unknown>words</unknown>"));
        Assert.Empty(Find("<filter id=\"f\"><feOffset dx=\"1\"/></filter><rect style=\"filter: url(#f)\"/>"));
        Assert.Empty(Find("<rect id=\"r\"/><rect filter=\"url(#r)\" clip-path=\"url(#r)\" fill=\"url(#r)\"/>"));
        Assert.Empty(Find("<clipPath id=\"c\"/><rect clip-path=\"url(#c)\"/>"));
        Assert.Empty(Find("<mask id=\"m\"/><rect mask=\"url(#m)\"/>"));
        Assert.Empty(Find("<marker id=\"k\"/><path marker-mid=\"url(#k)\"/>"));
        Assert.Empty(Find("<pattern id=\"p\"/><rect fill=\"url(#p)\"/>"));
    }
    /// <summary>Proves that a pattern template chain the model cannot follow like the element renderer is reported.</summary>
    [Fact]
    public void SvgModelFeatures_FindPending_PatternTemplateChain_IsReportedOnlyWhenItCannotBeFollowed()
    {
        // Arrange / Act / Assert: a chain of patterns is followed; one that reaches another element is not
        Assert.Empty(Find("<pattern id=\"a\" href=\"#b\"/><pattern id=\"b\"><rect width=\"1\" height=\"1\"/></pattern>"));
        Assert.Equal([SvgModelFeatures.PatternTemplateChain], Find("<g id=\"b\"><rect width=\"1\" height=\"1\"/></g><pattern id=\"a\" href=\"#b\"/>"));
        Assert.Contains(SvgModelFeatures.PatternTemplateChain, Find("<pattern id=\"a\" href=\"#b\"><metadata/></pattern><pattern id=\"b\"/>"));
        Assert.Contains(SvgModelFeatures.PatternTemplateChain, Find("<pattern id=\"a\"><style>x{}</style></pattern>"));
        Assert.Empty(Find("<pattern id=\"a\" href=\"#b\"><title>t</title></pattern><pattern id=\"b\"/>"));

        // A dropped element elsewhere in the document, or in a pattern that has content, does not matter
        Assert.Empty(Find("<metadata/><pattern id=\"a\" href=\"#b\"/><pattern id=\"b\"><rect width=\"1\" height=\"1\"/></pattern>"));
        Assert.Empty(Find("<pattern id=\"a\" href=\"#b\"><rect width=\"1\" height=\"1\"/><metadata/></pattern><pattern id=\"b\"/>"));
        Assert.Empty(Find("<pattern id=\"a\"><title>t</title><metadata/></pattern>"));
    }

    /// <summary>
    ///     Proves that a finding is tied to its own cause: an unrelated load finding does not flag a pattern without content,
    ///     and the occurrences of findings are counted per owner.
    /// </summary>
    [Fact]
    public void SvgModelFeatures_FindPending_UnrelatedFindings_DoNotFlagOtherNodes()
    {
        // Arrange / Act / Assert: an invalid value elsewhere is the only finding; the empty pattern chain is followed
        Assert.Equal([SvgModelFeatures.InvalidValues], Find("<pattern id=\"a\" href=\"#b\"/><pattern id=\"b\"/><rect fill=\"not-a-paint\"/>"));

        // A dropped element elsewhere does not flag it; one inside the pattern does, as the element renderer counts the dropped child
        Assert.Empty(Find("<pattern id=\"a\" href=\"#b\"/><pattern id=\"b\"/><metadata/>"));
        Assert.Contains(SvgModelFeatures.PatternTemplateChain, Find("<pattern id=\"a\" href=\"#b\"><metadata/></pattern><pattern id=\"b\"/>"));

        // Each owner counts once, and a clean document counts none
        Assert.Equal(0, SvgModelFeatures.CountOccurrences(SvgReader.Read("<svg xmlns=\"http://www.w3.org/2000/svg\"><rect width=\"1\" height=\"1\"/></svg>")));
        Assert.Equal(3, SvgModelFeatures.CountOccurrences(SvgReader.Read(
            "<svg xmlns=\"http://www.w3.org/2000/svg\"><rect fill=\"inherit\"/><rect stroke=\"initial\"/><rect fill=\"not-a-paint\"/></svg>")));
        Assert.Throws<ArgumentNullException>(() => SvgModelFeatures.CountOccurrences(null!));
    }
    /// <summary>Proves that font-relative lengths are ported: none is reported, with or without a font property.</summary>
    [Fact]
    public void SvgModelFeatures_FindPending_FontRelativeLengths_AreNotReported()
    {
        // Arrange / Act / Assert
        Assert.Empty(Find("<rect width=\"2em\" height=\"1rem\"/>"));
        Assert.Empty(Find("<g font-size=\"20\"><rect width=\"2em\" height=\"1\"/></g>"));
        Assert.Empty(Find("<rect width=\"2ex\" height=\"1\"/>"));
        Assert.Empty(Find("<rect width=\"calc(1px + 2ch)\" height=\"1\"/>"));
        Assert.Empty(Find("<marker id=\"k\" markerWidth=\"2ex\"/>"));
    }
    /// <summary>Proves that CSS-wide keywords and invalid values are reported as differences of meaning.</summary>
    [Fact]
    public void SvgModelFeatures_FindPending_KeywordsAndInvalidValues_AreReportedApart()
    {
        // Arrange / Act / Assert
        Assert.Equal([SvgModelFeatures.CssWideKeywords], Find("<g fill=\"red\"><rect fill=\"inherit\"/></g>"));
        Assert.Equal([SvgModelFeatures.CssWideKeywords], Find("<rect opacity=\"unset\"/>"));
        Assert.Empty(Find("<marker id=\"k\" overflow=\"inherit\"/>"));
        Assert.Equal([SvgModelFeatures.CssWideKeywords], Find("<path marker-end=\"inherit\"/>"));
        Assert.Equal([SvgModelFeatures.CssWideKeywords], Find("<image href=\"x.png\" image-rendering=\"initial\"/>"));
        Assert.Equal([SvgModelFeatures.CssWideKeywords], Find("<text text-anchor=\"initial\">a</text>"));
        Assert.Equal([SvgModelFeatures.InvalidValues], Find("<rect fill=\"not-a-paint\"/>"));
        Assert.Empty(Find("<rect clip-path=\"none\" mask=\"initial\" marker-start=\"none\"/>"));
        Assert.Empty(Find("<marker id=\"k\" overflow=\"initial\"/>"));
        Assert.Empty(Find("<g overflow=\"inherit\"><rect overflow=\"inherit\" width=\"5\" height=\"5\"/></g>"));
    }

    /// <summary>Proves that each place where the model follows the specifications and the element renderer does not is reported under its own code.</summary>
    [Fact]
    public void SvgModelFeatures_FindPending_ComplianceDifferences_AreReportedUnderTheirOwnCode()
    {
        // Arrange / Act / Assert: one case per code of the compliance table, and a neighbor that is not a difference
        Assert.Equal([SvgModelFeatures.CurrentColor], Find("<rect fill=\"currentColor\"/>"));
        Assert.Equal([SvgModelFeatures.CurrentColor], Find("<rect color=\"red\"/>"));
        Assert.Equal([SvgModelFeatures.CurrentColor], Find("<rect fill=\"url(#g) currentColor\"/>"));
        Assert.Equal([SvgModelFeatures.CurrentColor], Find("<linearGradient id=\"g\"><stop stop-color=\"currentColor\"/></linearGradient>"));
        Assert.Equal([SvgModelFeatures.Display], Find("<g display=\"none\"/>"));
        Assert.Equal([SvgModelFeatures.ContentInheritance], Find("<g fill=\"red\"><marker id=\"k\"/></g>"));
        Assert.Equal([SvgModelFeatures.ContentInheritance], Find("<pattern id=\"p\" fill=\"red\"/>"));
        Assert.Empty(Find("<marker id=\"k\" fill=\"red\"/>"));
        Assert.Equal([SvgModelFeatures.ClipRuleInheritance], Find("<clipPath id=\"c\" clip-rule=\"evenodd\"/>"));
        Assert.Equal([SvgModelFeatures.OrientUnits], Find("<marker id=\"k\" orient=\"1rad\"/>"));
        Assert.Empty(Find("<marker id=\"k\" orient=\"45\"/>"));
        Assert.Equal([SvgModelFeatures.ImageHrefUrl], Find("<image href=\" data:image/png;base64,AAAA\"/>"));
        Assert.Equal([SvgModelFeatures.ImageRenderingKeywords], Find("<image href=\"x.png\" image-rendering=\"high-quality\"/>"));
        Assert.Equal([SvgModelFeatures.SymbolInstance], Find("<symbol id=\"s\"/>"));
        Assert.Equal([SvgModelFeatures.TemplateAttributes], Find("<linearGradient id=\"t\" x2=\"0\"/><linearGradient id=\"g\" href=\"#t\"/>"));
        Assert.Equal([SvgModelFeatures.TemplateAttributes], Find("<pattern id=\"t\" width=\"2\"/><pattern id=\"p\" href=\"#t\"/>"));
        Assert.Empty(Find("<linearGradient id=\"t\"><stop/></linearGradient><linearGradient id=\"g\" href=\"#t\"/>"));
        Assert.Empty(Find("<linearGradient id=\"a\" href=\"#b\"/><linearGradient id=\"b\" href=\"#a\"/>"));
        Assert.All(SvgModelFeatures.ByDesign, feature => Assert.NotEmpty(feature));
    }

    /// <summary>Proves that a position binding is ported: it is not reported.</summary>
    [Fact]
    public void SvgModelFeatures_FindPending_PositionBinding_IsNotReported()
    {
        // Arrange / Act
        var document = SvgReader.Read($"<svg {Ns} xmlns:cn=\"https://demaconsulting.com/canvasnet\"><circle r=\"1\" cn:center=\"#i node:a\"/></svg>");

        // Assert
        Assert.Empty(SvgModelFeatures.FindPending(document));
    }

    /// <summary>Proves that the differences of meaning the model keeps on purpose are reported, and only then.</summary>
    [Fact]
    public void SvgModelFeatures_FindPending_DifferingSemantics_AreReportedApart()
    {
        // Arrange / Act / Assert: a dropped filter child, a style-sheet flood color, and a fractional weight
        Assert.Equal([SvgModelFeatures.DifferingSemantics], Find("<filter id=\"f\"><feOffset/><mystery/></filter>"));
        Assert.Equal([SvgModelFeatures.DifferingSemantics], Find("<filter id=\"f\"><feFlood style=\"flood-color: red\"/></filter>"));
        Assert.Empty(Find("<filter id=\"f\"><feFlood flood-color=\"red\"/></filter>"));
        Assert.Equal([SvgModelFeatures.DifferingSemantics], Find("<text font-weight=\"350.5\">a</text>"));
        Assert.Empty(Find("<text font-weight=\"350\">a</text>"));
        Assert.All(SvgModelFeatures.ByDesign, feature => Assert.NotEmpty(feature));
    }

    /// <summary>Proves that findings are distinct and sorted, and that a null document is refused.</summary>
    [Fact]
    public void SvgModelFeatures_FindPending_Findings_AreDistinctAndSorted()
    {
        // Arrange / Act: two invalid values and a keyword
        var found = Find("<rect fill=\"not-a-paint\"/><rect stroke=\"not-a-paint\" opacity=\"inherit\"/>");

        // Assert
        Assert.Equal([SvgModelFeatures.CssWideKeywords, SvgModelFeatures.InvalidValues], found);
        Assert.Throws<ArgumentNullException>(() => SvgModelFeatures.FindPending(null!));
    }

    /// <summary>Proves that the walk handles the deepest tree the reader accepts without recursing.</summary>
    [Fact]
    public void SvgModelFeatures_FindPending_DeepTree_IsWalkedIteratively()
    {
        // Arrange: 98 nested groups with a keyword at the bottom
        var body = string.Concat(Enumerable.Repeat("<g>", 98)) + "<rect opacity=\"inherit\"/>" + string.Concat(Enumerable.Repeat("</g>", 98));

        // Act / Assert
        Assert.Equal([SvgModelFeatures.CssWideKeywords], Find(body));
    }

    /// <summary>
    ///     Proves that a document with more findings than the diagnostics cap still reports its invalid values, because
    ///     the detector does not depend on the capped findings list.
    /// </summary>
    [Fact]
    public void SvgModelFeatures_FindPending_InvalidValueAfterDiagnosticsCap_StillReportsInvalidValues()
    {
        // Arrange: more unknown elements than the cap keeps, then one invalid value whose finding no longer fits
        var document = SvgReader.Read(
            $"<svg {Ns} viewBox=\"0 0 100 100\">"
            + string.Concat(Enumerable.Repeat("<mystery/>", SvgDiagnostics.MaxItems + 10))
            + "<rect width=\"10\" height=\"10\" fill=\"not-a-paint\"/></svg>");

        // Act
        var found = SvgModelFeatures.FindPending(document);

        // Assert: the findings list is full of other findings, yet the invalid value is known
        Assert.True(document.Diagnostics.Truncated);
        Assert.DoesNotContain(document.Diagnostics.Items, item => item.Code == "svg-invalid-value");
        Assert.True(document.Diagnostics.HasInvalidValue);
        Assert.Contains(SvgModelFeatures.InvalidValues, found);
    }

    /// <summary>Proves that a document without an invalid value does not report one, however many other findings it has.</summary>
    [Fact]
    public void SvgModelFeatures_FindPending_ManyOtherFindingsWithoutInvalidValue_ReportsNothing()
    {
        // Arrange
        var document = SvgReader.Read(
            $"<svg {Ns} viewBox=\"0 0 100 100\">"
            + string.Concat(Enumerable.Repeat("<mystery/>", SvgDiagnostics.MaxItems + 10))
            + "<rect width=\"10\" height=\"10\" fill=\"red\"/></svg>");

        // Act / Assert
        Assert.True(document.Diagnostics.Truncated);
        Assert.False(document.Diagnostics.HasInvalidValue);
        Assert.Empty(SvgModelFeatures.FindPending(document));
    }

    /// <summary>
    ///     Proves that a keyword the reader matches without regard to case or white space, but the element renderer matches
    ///     exactly, is reported as an invalid value, and that an exact spelling is not.
    /// </summary>
    [Fact]
    public void SvgModelFeatures_FindPending_KeywordSpelling_IsReportedOnlyWhenTheElementRendererWouldDropIt()
    {
        // Act / Assert: capitals and white space in an attribute, or capitals in a declaration, are reported
        Assert.Contains(SvgModelFeatures.InvalidValues, Find("<clipPath id=\"c\"><path clip-rule=\"EVENODD\" d=\"M0 0L9 9\"/></clipPath>"));
        Assert.Contains(SvgModelFeatures.InvalidValues, Find("<path fill-rule=\" evenodd \" d=\"M0 0L9 9\"/>"));
        Assert.Contains(SvgModelFeatures.InvalidValues, Find("<path style=\"stroke-linecap: ROUND\" d=\"M0 0L9 9\"/>"));
        Assert.Contains(SvgModelFeatures.InvalidValues, Find("<marker id=\"m\" overflow=\"Visible\"/>"));

        // The exact spelling, the spaces a declaration allows, the mixed case image-rendering keywords, and a property that
        // is not a keyword are all fine
        Assert.Empty(Find("<path fill-rule=\"evenodd\" style=\"stroke-linecap:  round \" d=\"M0 0L9 9\"/>"));
        Assert.Empty(Find("<image href=\"x.png\" width=\"1\" height=\"1\" image-rendering=\"optimizeSpeed\"/>"));
        Assert.Empty(Find("<rect width=\"1\" height=\"1\" opacity=\" 0.5 \"/>"));
    }
}
