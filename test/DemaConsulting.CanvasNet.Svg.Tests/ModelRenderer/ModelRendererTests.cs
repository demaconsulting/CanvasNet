using System.Text;

namespace DemaConsulting.CanvasNet.Svg.Tests.ModelRenderer;

/// <summary>
///     Subsystem tests of the model renderer: the dual-path parity harness over the whole corpus, with the coverage of
///     the port reported in the test output.
/// </summary>
public class ModelRendererTests(ITestOutputHelper output)
{
    /// <summary>The fewest corpus documents that must be fully ported and compared, so the parity test cannot pass empty.</summary>
    private const int MinimumComparedDocuments = 150;

    /// <summary>The fewest documents that must be rejected by both paths, which proves the fault and budget paths agree.</summary>
    private const int MinimumBothRejected = 10;

    /// <summary>Compares every document of the corpus once and caches the verdicts for the tests of the class.</summary>
    private static readonly Lazy<IReadOnlyList<ParityResult>> Results = new(() =>
        [.. SvgParityCorpus.All().Select(d => SvgParityHarness.Compare(d.Name, d.Svg, d.Width, d.Height))]);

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
        Assert.Equal(results.Count, identical + rejected + notPorted.Count + mismatched);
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
