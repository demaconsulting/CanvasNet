using DemaConsulting.CanvasNet.Svg.Model;
using DemaConsulting.CanvasNet.Svg.ModelRenderer;
using DemaConsulting.CanvasNet.Svg.Serialization;

namespace DemaConsulting.CanvasNet.Svg.Tests.ModelRenderer;

/// <summary>
///     Unit tests for the SvgModelFeatures unit: what the detector reports as pending in the port and what it lets through.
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
        // Arrange / Act: shapes, paint, a gradient, a pattern, a use of a symbol, a switch, units without a font, effects
        // that resolve, markers, an image, a nested svg, and dangling references
        var found = Find(
            "<defs><linearGradient id=\"g\"><stop offset=\"0\" stop-color=\"red\"/></linearGradient><symbol id=\"s\"><rect width=\"1\" height=\"1\"/></symbol>"
            + "<pattern id=\"p\" width=\"4\" height=\"4\"><rect width=\"2\" height=\"2\"/></pattern><clipPath id=\"c\"><rect width=\"5\" height=\"5\"/></clipPath>"
            + "<mask id=\"m\"><rect width=\"5\" height=\"5\" fill=\"white\"/></mask><marker id=\"k\"><path d=\"M0 0L1 1\"/></marker></defs>"
            + "<rect width=\"2em\" height=\"10mm\" fill=\"url(#g)\" stroke=\"url(#p)\" clip-path=\"url(#c)\" mask=\"url(#m)\" marker-end=\"url(#nothing)\"/>"
            + "<path d=\"M0 0L9 9\" marker-mid=\"url(#k)\"/><image href=\"x.png\" width=\"1\" height=\"1\"/><svg width=\"1\" height=\"1\"/>"
            + "<use href=\"#s\"/><switch><rect width=\"1\" height=\"1\"/></switch><mystery/>");

        // Assert
        Assert.Empty(found);
    }

    /// <summary>Proves that each element family that is not drawn yet is reported under its own code.</summary>
    [Fact]
    public void SvgModelFeatures_FindPending_ElementFamilies_AreReported()
    {
        // Arrange / Act / Assert: one document per family
        Assert.Equal([SvgModelFeatures.Text], Find("<text>a</text>"));
        Assert.Equal([SvgModelFeatures.Text], Find("<g><text><tspan>a</tspan></text></g>"));
        Assert.Equal([SvgModelFeatures.SkippedText], Find("<foreignObject><p>words</p></foreignObject>"));
        Assert.Equal([SvgModelFeatures.SkippedText], Find("<unknown>words</unknown>"));
    }

    /// <summary>Proves that a filter is reported only when its reference resolves to a filter, and that ported effects are not.</summary>
    [Fact]
    public void SvgModelFeatures_FindPending_ReferencesThatResolve_AreReportedForFilters()
    {
        // Arrange / Act / Assert: a resolving filter is reported, a reference to the wrong kind is not, and the ported
        // effects, markers, and patterns are not reported
        Assert.Equal([SvgModelFeatures.Filter], Find("<filter id=\"f\"/><rect style=\"filter: url(#f)\"/>"));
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

    /// <summary>Proves that font-relative lengths are reported only when the font can change their value.</summary>
    [Fact]
    public void SvgModelFeatures_FindPending_FontRelativeLengths_DependOnTheFont()
    {
        // Arrange / Act / Assert
        Assert.Empty(Find("<rect width=\"2em\" height=\"1rem\"/>"));
        Assert.Empty(Find("<g font-size=\"20\"><rect width=\"10\" height=\"10\"/></g>"));
        Assert.Equal([SvgModelFeatures.FontRelativeLengths], Find("<g font-size=\"20\"><rect width=\"2em\" height=\"1\"/></g>"));
        Assert.Equal([SvgModelFeatures.FontRelativeLengths], Find("<rect width=\"2ex\" height=\"1\"/>"));
        Assert.Equal([SvgModelFeatures.FontRelativeLengths], Find("<rect width=\"calc(1px + 2ch)\" height=\"1\"/>"));
        Assert.Equal([SvgModelFeatures.FontRelativeLengths], Find("<line x1=\"1\" stroke=\"red\" stroke-width=\"1em\" font-family=\"serif\" x2=\"2\"/>"));
        Assert.Empty(Find("<rect width=\"calc(1px + 2mm)\" height=\"min(3px, 5vw)\"/>"));
        Assert.Equal([SvgModelFeatures.FontRelativeLengths], Find("<image href=\"x.png\" width=\"2ex\" height=\"1\"/>"));
        Assert.Equal([SvgModelFeatures.FontRelativeLengths], Find("<marker id=\"k\" markerWidth=\"2ex\"/>"));
    }

    /// <summary>Proves that CSS-wide keywords and invalid values are reported as differences of meaning.</summary>
    [Fact]
    public void SvgModelFeatures_FindPending_KeywordsAndInvalidValues_AreReportedApart()
    {
        // Arrange / Act / Assert
        Assert.Equal([SvgModelFeatures.CssWideKeywords], Find("<g fill=\"red\"><rect fill=\"inherit\"/></g>"));
        Assert.Equal([SvgModelFeatures.CssWideKeywords], Find("<rect opacity=\"unset\"/>"));
        Assert.Equal([SvgModelFeatures.CssWideKeywords], Find("<marker id=\"k\" overflow=\"inherit\"/>"));
        Assert.Equal([SvgModelFeatures.CssWideKeywords], Find("<path marker-end=\"inherit\"/>"));
        Assert.Equal([SvgModelFeatures.CssWideKeywords], Find("<image href=\"x.png\" image-rendering=\"initial\"/>"));
        Assert.Equal([SvgModelFeatures.InvalidValues], Find("<rect fill=\"currentColor\"/>"));
        Assert.Empty(Find("<rect clip-path=\"none\" mask=\"initial\" marker-start=\"none\"/>"));
        Assert.Empty(Find("<marker id=\"k\" overflow=\"initial\"/>"));
        Assert.Empty(Find("<g overflow=\"inherit\"><rect overflow=\"inherit\" width=\"5\" height=\"5\"/></g>"));
    }

    /// <summary>Proves that a position binding is reported.</summary>
    [Fact]
    public void SvgModelFeatures_FindPending_PositionBinding_IsReported()
    {
        // Arrange / Act
        var document = SvgReader.Read($"<svg {Ns} xmlns:cn=\"https://demaconsulting.com/canvasnet\"><circle r=\"1\" cn:center=\"#i node:a\"/></svg>");

        // Assert
        Assert.Equal([SvgModelFeatures.PositionBindings], SvgModelFeatures.FindPending(document));
    }

    /// <summary>Proves that findings are distinct and sorted, and that a null document is refused.</summary>
    [Fact]
    public void SvgModelFeatures_FindPending_Findings_AreDistinctAndSorted()
    {
        // Arrange / Act: two texts and a filtered rectangle
        var found = Find("<text>a</text><text>b</text><filter id=\"f\"/><rect filter=\"url(#f)\"/>");

        // Assert
        Assert.Equal([SvgModelFeatures.Filter, SvgModelFeatures.Text], found);
        Assert.Throws<ArgumentNullException>(() => SvgModelFeatures.FindPending(null!));
    }

    /// <summary>Proves that the walk handles the deepest tree the reader accepts without recursing.</summary>
    [Fact]
    public void SvgModelFeatures_FindPending_DeepTree_IsWalkedIteratively()
    {
        // Arrange: 98 nested groups with a text at the bottom
        var body = string.Concat(Enumerable.Repeat("<g>", 98)) + "<text>deep</text>" + string.Concat(Enumerable.Repeat("</g>", 98));

        // Act / Assert
        Assert.Equal([SvgModelFeatures.Text], Find(body));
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
