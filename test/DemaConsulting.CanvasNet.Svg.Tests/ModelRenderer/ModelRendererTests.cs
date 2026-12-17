using System.Text;
using DemaConsulting.CanvasNet.Svg.ModelRenderer;

namespace DemaConsulting.CanvasNet.Svg.Tests.ModelRenderer;

/// <summary>
///     Subsystem tests of the model renderer: the dual-path parity harness over the whole corpus, with the coverage of
///     the port reported in the test output.
/// </summary>
public class ModelRendererTests(ITestOutputHelper output)
{
    /// <summary>The fewest corpus documents that must be fully ported and compared, so the parity test cannot pass empty.</summary>
    private const int MinimumComparedDocuments = 400;

    /// <summary>The fewest documents that must be rejected by both paths, which proves the fault and budget paths agree.</summary>
    private const int MinimumBothRejected = 25;

    /// <summary>
    ///     The most documents that may still be not yet ported (text, filters, and the few documents that differ by design),
    ///     so that a regression of the detector that sends a ported area back to "not yet ported" fails the test.
    /// </summary>
    private const int MaximumNotPortedDocuments = 25;

    /// <summary>Compares every document of the corpus once and caches the verdicts for the tests of the class.</summary>
    private static readonly Lazy<IReadOnlyList<ParityResult>> Results = new(() =>
        [.. SvgParityCorpus.All().Select(d => SvgParityHarness.Compare(d.Name, d.Svg, d.Width, d.Height, d.UseResolver))]);

    /// <summary>
    ///     Proves the dual-path parity of the ported feature areas: every document that the feature detector accepts
    ///     renders to exactly the same pixels, hints, and diagnostics through <c>SvgCodec</c> and through the model
    ///     renderer, or is rejected by both.
    /// </summary>
    [Fact]
    public void ModelRenderer_ParityCorpus_PortedDocumentsRenderIdentically()
    {
        // Arrange: the verdicts of the whole corpus
        var results = Results.Value;

        // Act: collect every document that differs between the two paths
        var failures = results
            .Where(r => r.Status is ParityStatus.Mismatch or ParityStatus.OutcomeMismatch)
            .Select(r => $"{r.Name}: {r.Status}: {r.Detail}")
            .ToList();

        // Assert: no ported document differs
        Assert.True(failures.Count == 0, "Parity failures:" + Environment.NewLine + string.Join(Environment.NewLine, failures));
    }

    /// <summary>
    ///     Proves that the parity test is not vacuous (a minimum of documents is compared and a minimum is rejected by
    ///     both paths) and reports the coverage of the port: the documents at exact parity, the documents not yet ported
    ///     with the features that keep them out, and the mismatches.
    /// </summary>
    [Fact]
    public void ModelRenderer_ParityCorpus_ReportsCoverageAndComparesEnough()
    {
        // Arrange: the verdicts of the whole corpus
        var results = Results.Value;

        // Act: count each verdict and record the coverage in the test output
        var identical = results.Count(r => r.Status == ParityStatus.Identical);
        var rejected = results.Count(r => r.Status == ParityStatus.BothRejected);
        var notPorted = results.Where(r => r.Status == ParityStatus.NotPorted).ToList();
        var mismatched = results.Count(r => r.Status is ParityStatus.Mismatch or ParityStatus.OutcomeMismatch);
        output.WriteLine(DescribeCoverage(results, identical, rejected, notPorted, mismatched));

        // Assert: enough documents were really compared, and none of the document count was lost
        Assert.True(identical + rejected >= MinimumComparedDocuments, $"Only {identical + rejected} documents were compared.");
        Assert.True(rejected >= MinimumBothRejected, $"Only {rejected} documents were rejected by both paths.");
        Assert.True(notPorted.Count <= MaximumNotPortedDocuments, $"{notPorted.Count} documents are not yet ported.");
        Assert.Equal(results.Count, identical + rejected + notPorted.Count + mismatched);
    }

    /// <summary>
    ///     Proves that the areas ported so far are never reported as pending: no document is kept out of the comparison for
    ///     a pattern, a clip path, a mask, a marker, an image, or a nested svg, so those areas stand at exact parity.
    /// </summary>
    [Fact]
    public void ModelRenderer_ParityCorpus_PortedAreasAreNeverPending()
    {
        // Arrange: the verdicts of the whole corpus, and the features that are still pending in the port
        var results = Results.Value;
        string[] pending =
        [
            SvgModelFeatures.Text,
            SvgModelFeatures.Filter,
            SvgModelFeatures.SkippedText,
            SvgModelFeatures.FontRelativeLengths,
            SvgModelFeatures.CssWideKeywords,
            SvgModelFeatures.InvalidValues,
            SvgModelFeatures.PositionBindings,
            SvgModelFeatures.PatternTemplateChain
        ];

        // Act: find any document that is kept out for another reason
        var unexpected = results
            .Where(r => r.Status == ParityStatus.NotPorted && r.Features.Any(f => !pending.Contains(f)))
            .Select(r => r.Name)
            .ToList();

        // Assert: and that the effects corpus is really compared (it holds no document that is only pending)
        Assert.Empty(unexpected);
        Assert.Contains(results, r => r.Name.StartsWith("effects:marker-", StringComparison.Ordinal) && r.Status == ParityStatus.Identical);
        Assert.Contains(results, r => r.Name.StartsWith("effects:pattern-", StringComparison.Ordinal) && r.Status == ParityStatus.Identical);
        Assert.Contains(results, r => r.Name.StartsWith("effects:clip-", StringComparison.Ordinal) && r.Status == ParityStatus.Identical);
        Assert.Contains(results, r => r.Name.StartsWith("effects:mask-", StringComparison.Ordinal) && r.Status == ParityStatus.Identical);
        Assert.Contains(results, r => r.Name.StartsWith("effects:image-", StringComparison.Ordinal) && r.Status == ParityStatus.Identical);
        Assert.DoesNotContain(results, r => r.Name.StartsWith("effects:", StringComparison.Ordinal) && r.Status == ParityStatus.NotPorted);
    }

    /// <summary>
    ///     Proves that the harness treats every deterministic budget and depth message as a limit error that both paths must
    ///     report identically, and a free-form fault as exempt.
    /// </summary>
    [Fact]
    public void ModelRenderer_ParityHarness_ComparesEveryDeterministicLimitMessage()
    {
        // Arrange: the messages of the render budgets and limits of the element renderer
        string[] limits =
        [
            "SVG element nesting exceeds the supported depth.",
            "SVG document resolves to too many total rendered elements.",
            "SVG document resolves to too much total path/point-list/text geometry-parsing work.",
            "SVG document resolves to too much total nested-filtered-group bounds pre-pass work.",
            "SVG document resolves to too much total nested-filtered-group bounds pre-pass geometry-parsing work.",
            "Exceeded the maximum <use> reference nesting depth.",
            "Exceeded the maximum <marker> reference nesting depth.",
            "The pattern's href chain contains a cycle.",
            "The numeric value '1e99' exceeds the maximum supported magnitude."
        ];

        // Act / Assert: each is a limit key equal to itself, and two different limits are a mismatch
        foreach (var message in limits)
        {
            Assert.Equal(message, SvgParityHarness.LimitKey(message));
        }

        Assert.Null(SvgParityHarness.LimitKey("Malformed d attribute on <path>: expected a number."));
        var verdict = SvgParityHarness.Judge(
            "limits", null, limits[0], null, limits[1], [], [], new SvgCodec.RenderDiagnostics(), new SvgCodec.RenderDiagnostics());
        Assert.Equal(ParityStatus.Mismatch, verdict.Status);
    }

    /// <summary>
    ///     Proves that the fixture files and the round-trip documents are part of the compared corpus, so the parity
    ///     claim covers the fixtures of the test project and not only the documents written for it.
    /// </summary>
    [Fact]
    public void ModelRenderer_ParityCorpus_ContainsFixturesAndRoundTripDocuments()
    {
        // Arrange: the verdicts of the whole corpus
        var results = Results.Value;

        // Act: find the verdicts of the fixtures and of the round-trip documents
        var fixtures = results.Where(r => r.Name.StartsWith("fixture:", StringComparison.Ordinal)).ToList();
        var roundTrip = results.Where(r => r.Name.StartsWith("roundtrip:", StringComparison.Ordinal)).ToList();

        // Assert: both families are present, and at least one fixture is fully ported and compared
        Assert.NotEmpty(fixtures);
        Assert.NotEmpty(roundTrip);
        Assert.Contains(fixtures, r => r.Status == ParityStatus.Identical);
    }

    /// <summary>Formats the coverage report for the test output and the verification document.</summary>
    /// <param name="results">All verdicts.</param>
    /// <param name="identical">The documents at exact parity.</param>
    /// <param name="rejected">The documents rejected by both paths.</param>
    /// <param name="notPorted">The documents not yet ported.</param>
    /// <param name="mismatched">The documents that differ.</param>
    /// <returns>The report text.</returns>
    private static string DescribeCoverage(
        IReadOnlyList<ParityResult> results,
        int identical,
        int rejected,
        IReadOnlyList<ParityResult> notPorted,
        int mismatched)
    {
        var report = new StringBuilder();
        report.AppendLine($"Model renderer parity: {results.Count} documents");
        report.AppendLine($"  at exact parity:        {identical}");
        report.AppendLine($"  rejected by both paths: {rejected}");
        report.AppendLine($"  not yet ported:         {notPorted.Count}");
        report.AppendLine($"  mismatches:             {mismatched}");
        foreach (var group in notPorted
                     .SelectMany(r => r.Features.Select(f => (Feature: f, r.Name)))
                     .GroupBy(x => x.Feature)
                     .OrderByDescending(g => g.Count())
                     .ThenBy(g => g.Key, StringComparer.Ordinal))
        {
            report.AppendLine($"  not yet ported because of {group.Key}: {group.Count()} documents");
        }

        foreach (var name in notPorted.Where(r => r.Name.StartsWith("fixture:", StringComparison.Ordinal)).Select(r => r.Name))
        {
            report.AppendLine($"  fixture not yet ported: {name}");
        }

        return report.ToString();
    }
}
