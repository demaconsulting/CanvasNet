using DemaConsulting.CanvasNet.Fuzz.Targets;

namespace DemaConsulting.CanvasNet.Vsdx.Tests.Fuzz;

/// <summary>
///     Replays the committed Visio seeds of the <c>office</c> fuzz target on every test run.
/// </summary>
/// <remarks>
///     The target source files of the fuzz harness (<c>fuzz/DemaConsulting.CanvasNet.Fuzz</c>) are compiled into this
///     assembly, so a defect that the fuzzer once found (kept as a <c>regression-*.seed</c> file) cannot return
///     unnoticed. The seeds of the <c>office</c> corpus start with a selector byte; this class replays the ones that
///     select a drawing, and the PowerPoint test project replays the others. See the core test project for the other
///     targets.
/// </remarks>
public class FuzzCorpusReplayTests
{
    /// <summary>
    ///     Verifies that every drawing of the office corpus is handled by the office target.
    /// </summary>
    [Fact]
    public void FuzzCorpus_Replay_OfficeVsdx_EveryInputIsHandled()
    {
        // Arrange - the seeds that select a drawing; an empty list would replay nothing and pass vacuously
        var seeds = CorpusReplay.Seeds(CorpusReplay.TestFolder("office"))
            .Where(path => OfficeSelector.IsVsdx(File.ReadAllBytes(path)))
            .ToList();
        Assert.NotEmpty(seeds);

        // Act - the drawing reader runs on the file after the selector byte; all defects are reported at once
        var failures = CorpusReplay.Run(OfficeSelectorTarget, seeds);

        // Assert
        Assert.True(failures.Count == 0, $"Drawings of target 'office' that exposed a defect:{Environment.NewLine}{string.Join(Environment.NewLine, failures)}");
    }

    /// <summary>
    ///     Verifies that the drawing reader of the office target handles input that is not a package, and an empty
    ///     input, as a malformed package.
    /// </summary>
    [Fact]
    public void FuzzCorpus_Replay_OfficeVsdx_MalformedInput_IsHandled()
    {
        // Act
        var empty = Record.Exception(() => VsdxTarget.Run([]));
        var text = Record.Exception(() => VsdxTarget.Run("PK not a package"u8));

        // Assert - the documented InvalidDataException is contained by the target
        Assert.Null(empty);
        Assert.Null(text);
    }

    /// <summary>
    ///     Runs the drawing reader of an <c>office</c> input.
    /// </summary>
    /// <param name="data">The input: the selector byte, then the file.</param>
    private static void OfficeSelectorTarget(ReadOnlySpan<byte> data) => VsdxTarget.Run(OfficeSelector.File(data));
}
