using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using DemaConsulting.CanvasNet.Canvas;

namespace DemaConsulting.CanvasNet.Pdf.Tests;

/// <summary>
///     Corpus comparison of the two PDF backends: renders the first pages of every PDF of a corpus folder
///     with the built-in parser and with the trial PdfKit-driven path, and reports - per file - both
///     outcomes and the pixel difference of the two renderings. A measurement harness, not a regression
///     test: it only runs when <c>CANVASNET_PDF_CORPUS</c> names the corpus folder, and writes a
///     tab-separated report to <c>CANVASNET_PDF_CORPUS_REPORT</c> (default: a file in the temp folder).
///     <c>CANVASNET_PDF_CORPUS_PAGES</c> (default <c>1</c>) is the number of leading pages compared per file;
///     <c>CANVASNET_PDF_CORPUS_DPI</c> (default <c>36</c>) the resolution.
/// </summary>
/// <remarks>
///     Report columns: file, built-in outcome, PdfKit outcome (<c>ok</c> or <c>ExceptionType: message</c>),
///     pixel size of the first page, differing pixel count (all compared pages), maximum channel difference,
///     built-in page count, PdfKit page count, PdfKit content issues (kind counts). An exact match has a
///     differing pixel count of <c>0</c>.
/// </remarks>
public class PdfKitCorpusParityTests
{
    /// <summary>The environment variable naming the corpus folder.</summary>
    private const string CorpusVariable = "CANVASNET_PDF_CORPUS";

    /// <summary>The environment variable naming the report file.</summary>
    private const string ReportVariable = "CANVASNET_PDF_CORPUS_REPORT";

    /// <summary>The environment variable giving the number of leading pages compared per file.</summary>
    private const string PagesVariable = "CANVASNET_PDF_CORPUS_PAGES";

    /// <summary>The environment variable giving the resolution of the compared renderings, in dots per inch.</summary>
    private const string DpiVariable = "CANVASNET_PDF_CORPUS_DPI";

    /// <summary>Renders every corpus file with both backends and writes the comparison report.</summary>
    [Fact]
    public void PdfKitCorpus_RenderWithBothBackends_WritesComparisonReport()
    {
        var folder = Environment.GetEnvironmentVariable(CorpusVariable);
        Assert.SkipWhen(string.IsNullOrEmpty(folder) || !Directory.Exists(folder), $"Set {CorpusVariable} to a folder of PDF files to run the corpus comparison.");

        var reportPath = Environment.GetEnvironmentVariable(ReportVariable)
            ?? Path.Combine(Path.GetTempPath(), "canvasnet-pdf-corpus-parity.tsv");
        var pages = int.Parse(Environment.GetEnvironmentVariable(PagesVariable) ?? "1", CultureInfo.InvariantCulture);
        var dpi = float.Parse(Environment.GetEnvironmentVariable(DpiVariable) ?? "36", CultureInfo.InvariantCulture);
        var rows = new ConcurrentBag<string>();
        var files = Directory.GetFiles(folder, "*.pdf", SearchOption.AllDirectories);
        Parallel.ForEach(
            files,
            new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) },
            file => rows.Add(Compare(file, pages, dpi)));

        File.WriteAllLines(reportPath, rows.Order(StringComparer.Ordinal), Encoding.UTF8);
        Assert.NotEmpty(rows);
    }

    /// <summary>The outcome of rendering the leading pages of a document with one backend.</summary>
    /// <param name="Surfaces">The rendered pages (disposed by the caller).</param>
    /// <param name="Outcome"><c>ok</c>, or the exception that stopped the rendering.</param>
    /// <param name="PageCount">The document's page count, or <c>-</c> when it could not be opened.</param>
    /// <param name="Issues">The PdfKit content issues reported, as <c>Kind=count</c> pairs.</param>
    /// <param name="Milliseconds">The time open and render took (reported only, never asserted).</param>
    private sealed record RenderOutcome(List<Surface> Surfaces, string Outcome, string PageCount, string Issues, long Milliseconds);

    /// <summary>Renders one file with both backends and formats the report row.</summary>
    private static string Compare(string file, int pages, float dpi)
    {
        var bytes = File.ReadAllBytes(file);
        var legacy = Render(bytes, PdfDocument.PdfBackend.Legacy, pages, dpi);
        var kit = Render(bytes, PdfDocument.PdfBackend.PdfKit, pages, dpi);
        try
        {
            var size = legacy.Surfaces.Count == 0 ? "-" : $"{legacy.Surfaces[0].Width}x{legacy.Surfaces[0].Height}";
            var differing = "-";
            var maxDifference = "-";
            if (legacy.Outcome == "ok" && kit.Outcome == "ok" && legacy.Surfaces.Count == kit.Surfaces.Count)
            {
                var total = 0;
                var max = 0;
                for (var page = 0; page < legacy.Surfaces.Count; page++)
                {
                    var (count, pageMax) = Difference(legacy.Surfaces[page], kit.Surfaces[page]);
                    total += count;
                    max = Math.Max(max, pageMax);
                }

                differing = total.ToString(CultureInfo.InvariantCulture);
                maxDifference = max.ToString(CultureInfo.InvariantCulture);
            }

            return string.Join(
                '\t',
                Path.GetFileName(file),
                legacy.Outcome,
                kit.Outcome,
                size,
                differing,
                maxDifference,
                legacy.PageCount,
                kit.PageCount,
                kit.Issues,
                legacy.Milliseconds,
                kit.Milliseconds);
        }
        finally
        {
            legacy.Surfaces.ForEach(surface => surface.Dispose());
            kit.Surfaces.ForEach(surface => surface.Dispose());
        }
    }

    /// <summary>Opens a document with a backend and renders its leading pages, capturing the outcome instead of throwing.</summary>
    private static RenderOutcome Render(byte[] bytes, PdfDocument.PdfBackend backend, int pages, float dpi)
    {
        var surfaces = new List<Surface>();
        var pageCount = "-";
        var issues = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            using var stream = new MemoryStream(bytes, writable: false);
            using var document = PdfDocument.Open(stream, null, backend);
            pageCount = document.PageCount.ToString(CultureInfo.InvariantCulture);
            for (var page = 0; page < Math.Min(pages, document.PageCount); page++)
            {
                surfaces.Add(document.Render(page, dpi));
                foreach (var issue in document.KitIssues)
                {
                    issues[issue.Kind.ToString()] = issues.GetValueOrDefault(issue.Kind.ToString()) + 1;
                }

                if (document.KitInlineImagesSkipped > 0)
                {
                    issues["InlineImagesSkipped"] = issues.GetValueOrDefault("InlineImagesSkipped") + document.KitInlineImagesSkipped;
                }
            }

            return new RenderOutcome(surfaces, "ok", pageCount, string.Join(',', issues.Select(pair => $"{pair.Key}={pair.Value}")), clock.ElapsedMilliseconds);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            var message = ex.Message.ReplaceLineEndings(" ");
            return new RenderOutcome(surfaces, $"{ex.GetType().Name}: {message[..Math.Min(160, message.Length)]}", pageCount, string.Empty, clock.ElapsedMilliseconds);
        }
    }

    /// <summary>Counts the pixels that differ between two same-size surfaces and finds the largest channel difference.</summary>
    private static (int Count, int Max) Difference(Surface a, Surface b)
    {
        if (a.Width != b.Width || a.Height != b.Height)
        {
            return (a.Width * a.Height, 255);
        }

        var count = 0;
        var max = 0;
        for (var y = 0; y < a.Height; y++)
        {
            var rowA = a.GetRowSpan(y);
            var rowB = b.GetRowSpan(y);
            for (var x = 0; x < rowA.Length; x++)
            {
                var p = rowA[x];
                var q = rowB[x];
                var difference = Math.Max(
                    Math.Max(Math.Abs(p.R - q.R), Math.Abs(p.G - q.G)),
                    Math.Max(Math.Abs(p.B - q.B), Math.Abs(p.A - q.A)));
                if (difference != 0)
                {
                    count++;
                    max = Math.Max(max, difference);
                }
            }
        }

        return (count, max);
    }
}
