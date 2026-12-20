using DemaConsulting.CanvasNet.Fuzz.Targets;

namespace DemaConsulting.CanvasNet.Pptx.Tests.Fuzz;

/// <summary>
///     Replays the committed PowerPoint seeds of the <c>office</c> fuzz target on every test run.
/// </summary>
/// <remarks>
///     The target source files of the fuzz harness (<c>fuzz/DemaConsulting.CanvasNet.Fuzz</c>) are compiled into this
///     assembly, so a defect that the fuzzer once found (kept as a <c>regression-*.seed</c> file) cannot return
///     unnoticed. The seeds of the <c>office</c> corpus start with a selector byte; this class replays the ones that
///     select a presentation, and the Visio test project replays the others. See the core test project for the other
///     targets.
/// </remarks>
public class FuzzCorpusReplayTests
{
    /// <summary>
    ///     Verifies that every presentation of the office corpus is handled by the office target.
    /// </summary>
    [Fact]
    public void FuzzCorpus_Replay_OfficePptx_EveryInputIsHandled()
    {
        // Arrange - the seeds that select a presentation; an empty list would replay nothing and pass vacuously
        var seeds = CorpusReplay.Seeds(CorpusReplay.TestFolder("office"))
            .Where(path => OfficeSelector.IsPptx(File.ReadAllBytes(path)))
            .ToList();
        Assert.NotEmpty(seeds);

        // Act - the whole target runs, so the selector is replayed too; all defects are reported at once
        var failures = CorpusReplay.Run(OfficeSelectorTarget, seeds);

        // Assert
        Assert.True(failures.Count == 0, $"Presentations of target 'office' that exposed a defect:{Environment.NewLine}{string.Join(Environment.NewLine, failures)}");
    }

    /// <summary>
    ///     Verifies that the presentation reader of the office target handles input that is not a package, and an
    ///     empty input, as a malformed package.
    /// </summary>
    [Fact]
    public void FuzzCorpus_Replay_OfficePptx_MalformedInput_IsHandled()
    {
        // Act
        var empty = Record.Exception(() => PptxTarget.Run([]));
        var text = Record.Exception(() => PptxTarget.Run("PK not a package"u8));

        // Assert - the documented InvalidDataException is contained by the target
        Assert.Null(empty);
        Assert.Null(text);
    }

    /// <summary>
    ///     Runs the presentation reader of an <c>office</c> input.
    /// </summary>
    /// <param name="data">The input: the selector byte, then the file.</param>
    private static void OfficeSelectorTarget(ReadOnlySpan<byte> data) => PptxTarget.Run(OfficeSelector.File(data));
}
