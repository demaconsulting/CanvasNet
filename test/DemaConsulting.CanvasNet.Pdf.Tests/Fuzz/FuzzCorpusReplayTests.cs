using DemaConsulting.CanvasNet.Fuzz.Targets;

namespace DemaConsulting.CanvasNet.Pdf.Tests.Fuzz;

/// <summary>
///     Replays the committed seed corpus of the <c>pdf</c> fuzz target on every test run.
/// </summary>
/// <remarks>
///     The target source files of the fuzz harness (<c>fuzz/DemaConsulting.CanvasNet.Fuzz</c>) are compiled into this
///     assembly, so a defect that the fuzzer once found (kept as a <c>regression-*.seed</c> file) cannot return
///     unnoticed. See the core test project for the other targets.
/// </remarks>
public class FuzzCorpusReplayTests
{
    /// <summary>
    ///     Verifies that every input of the PDF corpus is handled by the PDF target.
    /// </summary>
    [Fact]
    public void FuzzCorpus_Replay_Pdf_EveryInputIsHandled()
    {
        // Arrange - an empty corpus would replay nothing and pass vacuously
        var seeds = CorpusReplay.Seeds(CorpusReplay.TestFolder("pdf"));
        Assert.NotEmpty(seeds);

        // Act - every seed is replayed, so all defects are reported at once
        var failures = CorpusReplay.Run(PdfTarget.Run, seeds);

        // Assert
        Assert.True(failures.Count == 0, $"Seeds of target 'pdf' that exposed a defect:{Environment.NewLine}{string.Join(Environment.NewLine, failures)}");
    }

    /// <summary>
    ///     Verifies that the PDF target handles input that is not a document, and an empty input, as a PDF that PdfKit
    ///     cannot open.
    /// </summary>
    [Fact]
    public void FuzzCorpus_Replay_Pdf_MalformedInput_IsHandled()
    {
        // Act
        var empty = Record.Exception(() => PdfTarget.Run([]));
        var text = Record.Exception(() => PdfTarget.Run("%PDF-1.7 not a document"u8));

        // Assert - the documented InvalidDataException is contained by the target
        Assert.Null(empty);
        Assert.Null(text);
    }
}
