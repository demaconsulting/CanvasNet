using System.Numerics;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Svg.Model;
using DemaConsulting.CanvasNet.Svg.Serialization;

namespace DemaConsulting.CanvasNet.Svg.Tests.Serialization;

/// <summary>
///     Unit tests for the parts of the reader and the renderer that concern the root element and the at-rules of style
///     sheets: the <c>transform</c> and the stated <c>preserveAspectRatio</c> of the outermost <c>svg</c>, the evaluation of
///     <c>@media</c> rules for the static rendering, and the findings for the at-rules that are not applied.
/// </summary>
public class SvgRootAndStyleRuleTests
{
    /// <summary>The SVG namespace declaration.</summary>
    private const string Ns = "xmlns='http://www.w3.org/2000/svg'";

    /// <summary>
    ///     Gets the fill color of a shape of a document.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="id">The id of the shape.</param>
    /// <returns>The fill color as <c>#rrggbb</c>, or <c>none</c> / <c>unset</c>.</returns>
    private static string Fill(SvgDocument document, string id)
    {
        var style = ((SvgShape)document.Find(id)!).Style;
        if (style.Fill.Value is SvgPaintColor color)
        {
            return $"#{color.Color.R:x2}{color.Color.G:x2}{color.Color.B:x2}";
        }

        return style.Fill.Kind == SvgValueKind.Unspecified ? "unset" : "none";
    }

    /// <summary>
    ///     Proves that the <c>transform</c> of the outermost <c>svg</c> is bound on the root, written back, and equal after a
    ///     round trip.
    /// </summary>
    [Fact]
    public void SvgReader_Read_RootTransform_IsBoundAndRoundTrips()
    {
        // Arrange / Act
        var document = SvgReader.Read($"<svg {Ns} viewBox='0 0 100 100' transform='translate(10 20) rotate(90)'><rect id='r' width='5' height='5'/></svg>");
        var text = SvgWriter.WriteToString(document);
        var reread = SvgReader.Read(text);

        // Assert
        Assert.NotNull(document.Root.Transform);
        Assert.Equal((10f, 20f), (document.Root.Transform.Value.M31, document.Root.Transform.Value.M32));
        Assert.Equal(1f, MathF.Abs(document.Root.Transform.Value.M12), 3);
        Assert.Contains("transform=\"", text, StringComparison.Ordinal);
        Assert.Equal(document, reread);
        Assert.Empty(document.DroppedAttributes);
    }

    /// <summary>
    ///     Proves that the renderer applies the <c>transform</c> of the outermost <c>svg</c> to the viewport: the document is
    ///     drawn translated, and scaled, in the units of the size of the document.
    /// </summary>
    [Fact]
    public void SvgCodec_Load_RootTransform_IsAppliedToTheViewport()
    {
        // Arrange: a 40 by 40 square at the origin of a 100 by 100 document, translated by 50, and scaled by one half
        var shifted = $"<svg {Ns} viewBox='0 0 100 100' transform='translate(50 50)'><rect width='40' height='40' fill='red'/></svg>";
        var scaled = $"<svg {Ns} viewBox='0 0 100 100' transform='scale(.5)'><rect width='40' height='40' fill='red'/></svg>";

        // Act: at twice the size, so that the transform is in the units of the document and not of the pixels
        using var shiftedSurface = SvgLengthTestSupport.Render(shifted, 200, 200);
        using var scaledSurface = SvgLengthTestSupport.Render(scaled, 200, 200);

        // Assert: the square is at 50..90 (pixels 100..180) and at 0..20 (pixels 0..40)
        Assert.Equal((255, 0), (shiftedSurface[140, 140].A, shiftedSurface[40, 40].A));
        Assert.Equal((255, 0, 0), (shiftedSurface[140, 140].R, shiftedSurface[140, 140].G, shiftedSurface[140, 140].B));
        Assert.Equal((255, 0), (scaledSurface[30, 30].A, scaledSurface[60, 60].A));
    }

    /// <summary>
    ///     Proves that a <c>preserveAspectRatio</c> on the root that states the default is told apart from none, is written
    ///     back, and is equal after a round trip; and that a value that cannot be read counts as none.
    /// </summary>
    [Fact]
    public void SvgReader_Read_RootPreserveAspectRatio_KeepsWhetherItWasSpecified()
    {
        // Arrange / Act
        var none = SvgReader.Read($"<svg {Ns} viewBox='0 0 1 1'/>");
        var explicitDefault = SvgReader.Read($"<svg {Ns} viewBox='0 0 1 1' preserveAspectRatio='xMidYMid meet'/>");
        var other = SvgReader.Read($"<svg {Ns} viewBox='0 0 1 1' preserveAspectRatio='xMinYMin slice'/>");
        var invalid = SvgReader.Read($"<svg {Ns} viewBox='0 0 1 1' preserveAspectRatio='nonsense'/>");
        var text = SvgWriter.WriteToString(explicitDefault);

        // Assert
        Assert.Equal(
            [(false, SvgAspectRatio.Default), (true, SvgAspectRatio.Default), (true, new SvgAspectRatio(SvgAlign.XMinYMin, true)), (false, SvgAspectRatio.Default)],
            new[] { none, explicitDefault, other, invalid }.Select(d => (d.Root.AspectRatioSpecified, d.Root.AspectRatio)));
        Assert.Contains("preserveAspectRatio=\"xMidYMid\"", text, StringComparison.Ordinal);
        Assert.Equal(explicitDefault, SvgReader.Read(text));
        Assert.NotEqual(none, explicitDefault);
        Assert.DoesNotContain("preserveAspectRatio", SvgWriter.WriteToString(none), StringComparison.Ordinal);
    }

    /// <summary>
    ///     Proves that <c>@media</c> rules are evaluated for the static rendering, against the size of the document: the
    ///     types <c>all</c> and <c>screen</c> match and <c>print</c> does not, the size, orientation, and aspect ratio
    ///     features compare with the viewBox, the preferences are those of a light static screen, <c>and</c>, <c>not</c>,
    ///     <c>only</c>, and the comma are understood, and blocks nest.
    /// </summary>
    /// <param name="query">The media query.</param>
    /// <param name="matches">Whether its rules apply to a document of 200 by 100.</param>
    [Theory]
    [InlineData("all", true)]
    [InlineData("screen", true)]
    [InlineData("print", false)]
    [InlineData("speech", false)]
    [InlineData("not print", true)]
    [InlineData("only screen", true)]
    [InlineData("print, screen", true)]
    [InlineData("print, speech", false)]
    [InlineData("(min-width: 200px)", true)]
    [InlineData("(min-width: 201px)", false)]
    [InlineData("(max-width: 200px)", true)]
    [InlineData("(width: 200px)", true)]
    [InlineData("(height: 100px)", true)]
    [InlineData("(max-height: 99px)", false)]
    [InlineData("screen and (min-width: 100px) and (max-width: 300px)", true)]
    [InlineData("screen and (min-width: 100px) and (max-width: 150px)", false)]
    [InlineData("(min-width: 10em)", true)]
    [InlineData("(min-width: 13em)", false)]
    [InlineData("(orientation: landscape)", true)]
    [InlineData("(orientation: portrait)", false)]
    [InlineData("(aspect-ratio: 2/1)", true)]
    [InlineData("(min-aspect-ratio: 3/1)", false)]
    [InlineData("(prefers-color-scheme: light)", true)]
    [InlineData("(prefers-color-scheme: dark)", false)]
    [InlineData("(prefers-reduced-motion: no-preference)", true)]
    [InlineData("(prefers-reduced-motion: reduce)", false)]
    [InlineData("(hover: none)", true)]
    [InlineData("(hover: hover)", false)]
    [InlineData("(min-resolution: 1dppx)", true)]
    [InlineData("(min-resolution: 2dppx)", false)]
    [InlineData("(min-color: 1)", true)]
    [InlineData("(monochrome)", false)]
    [InlineData("not all and (min-width: 300px)", true)]
    public void SvgReader_Read_MediaRule_IsEvaluatedForTheStaticRendering(string query, bool matches)
    {
        // Arrange / Act
        var document = SvgReader.Read($"<svg {Ns} viewBox='0 0 200 100'><style>rect{{fill:#111111}} @media {query} {{ rect{{fill:#222222}} }}</style><rect id='r' width='1' height='1'/></svg>");

        // Assert: the rule of the block wins when the query matches, and nothing is reported for a query that is understood
        Assert.Equal(matches ? "#222222" : "#111111", Fill(document, "r"));
        Assert.DoesNotContain(document.Diagnostics.Items, d => d.Code.StartsWith("svg-unsupported-", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Proves that the size the queries are evaluated against is the size of the document: the <c>viewBox</c>, else the
    ///     absolute <c>width</c> and <c>height</c>, else 300 by 150.
    /// </summary>
    [Fact]
    public void SvgReader_Read_MediaRule_UsesTheSizeOfTheDocument()
    {
        // Arrange
        const string Sheet = "<style>@media (width: 640px) { rect{fill:#222222} } @media (width: 300px) and (height: 150px) { rect{fill:#333333} }</style><rect id='r' width='1' height='1'/>";

        // Act
        var viewBox = SvgReader.Read($"<svg {Ns} viewBox='0 0 640 480' width='10' height='10'>{Sheet}</svg>");
        var size = SvgReader.Read($"<svg {Ns} width='640' height='480'>{Sheet}</svg>");
        var neither = SvgReader.Read($"<svg {Ns}>{Sheet}</svg>");
        var relative = SvgReader.Read($"<svg {Ns} width='100%' height='50%'>{Sheet}</svg>");

        // Assert
        Assert.Equal(["#222222", "#222222", "#333333", "#333333"], new[] { viewBox, size, neither, relative }.Select(d => Fill(d, "r")));
    }

    /// <summary>
    ///     Proves that nested <c>@media</c> blocks apply only when each query matches, that the rules after a block keep their
    ///     order, and that a block that does not match holds nothing that is reported.
    /// </summary>
    [Fact]
    public void SvgReader_Read_NestedMediaRules_ApplyInSourceOrder()
    {
        // Arrange / Act
        var document = SvgReader.Read(
            $"<svg {Ns} viewBox='0 0 200 100'><style>@media screen {{ rect{{fill:#111111}} @media (min-width: 100px) {{ rect{{fill:#222222}} }} @media print {{ rect{{fill:#444444}} @font-face {{ font-family: X }} }} }} rect{{stroke:#333333}}</style>"
            + "<rect id='r' width='1' height='1'/></svg>");

        // Assert
        Assert.Equal("#222222", Fill(document, "r"));
        Assert.Equal(new SvgPaintColor(new Rgba32(0x33, 0x33, 0x33, 255)), ((SvgShape)document.Find("r")!).Style.Stroke.Value);
        Assert.Empty(document.Diagnostics.Items);
    }

    /// <summary>
    ///     Proves that a media query the evaluation does not understand counts as not matching and is reported, once for each
    ///     distinct query with the line of the <c>style</c> element, and that the reader still applies the other rules.
    /// </summary>
    [Fact]
    public void SvgReader_Read_MediaQueryThatIsNotEvaluated_IsReported()
    {
        // Arrange / Act: the range syntax, an unknown feature, and a bare word after the type
        var document = SvgReader.Read(
            $"<svg {Ns} viewBox='0 0 200 100'>\n<style>rect{{fill:#111111}} @media (width >= 100px) {{ rect{{fill:#222222}} }} @media (device-posture: folded) {{ rect{{fill:#333333}} }} @media screen foo {{ rect{{fill:#444444}} }}</style>"
            + "<rect id='r' width='1' height='1'/></svg>");

        // Assert: none of the blocks applied, and each query is a finding
        Assert.Equal("#111111", Fill(document, "r"));
        var findings = document.Diagnostics.Items.Where(d => d.Code == "svg-unsupported-media-query").ToList();
        Assert.Equal(3, findings.Count);
        Assert.All(findings, d => Assert.Equal(("style", 2), (d.Element, d.Line)));
        Assert.Contains("(width >= 100px)", findings[0].Message, StringComparison.Ordinal);
        Assert.Contains("(device-posture: folded)", findings[1].Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Proves that the at-rules that are not applied are reported with their line, aggregated by kind: <c>@font-face</c>
    ///     (CanvasNet resolves fonts itself), <c>@import</c>, and any other at-rule, while <c>@charset</c> and
    ///     <c>@namespace</c> are not findings, and the rules around them still apply.
    /// </summary>
    [Fact]
    public void SvgReader_Read_AtRulesThatAreNotApplied_AreReportedOncePerKind()
    {
        // Arrange / Act
        var document = SvgReader.Read(
            $"<svg {Ns} viewBox='0 0 200 100'>\n<style>@charset \"utf-8\"; @namespace svg url(http://www.w3.org/2000/svg); @import url('a;b.css');"
            + " @font-face { font-family: A; src: url(a.ttf) } @font-face { font-family: B; src: url(b.ttf) } rect{fill:#111111}"
            + " @keyframes k { from { opacity: 0 } to { opacity: 1 } } @supports (display: grid) { rect{fill:#222222} } @page { size: A4 }</style>"
            + "<rect id='r' width='1' height='1'/></svg>");

        // Assert: the rules stay, and every kind is a finding once, with how often it was met
        Assert.Equal("#111111", Fill(document, "r"));
        var findings = document.Diagnostics.Items.Where(d => d.Code == "svg-unsupported-at-rule").ToList();
        Assert.Equal(5, findings.Count);
        Assert.Contains("@import", findings[0].Message, StringComparison.Ordinal);
        Assert.Contains("@font-face", findings[1].Message, StringComparison.Ordinal);
        Assert.Contains("(2 times)", findings[1].Message, StringComparison.Ordinal);
        Assert.Contains("fonts itself", findings[1].Message, StringComparison.Ordinal);
        Assert.Contains("@keyframes", findings[2].Message, StringComparison.Ordinal);
        Assert.Contains("@supports", findings[3].Message, StringComparison.Ordinal);
        Assert.Contains("@page", findings[4].Message, StringComparison.Ordinal);
        Assert.All(findings, d => Assert.Equal(("style", 2), (d.Element, d.Line)));
    }
}
