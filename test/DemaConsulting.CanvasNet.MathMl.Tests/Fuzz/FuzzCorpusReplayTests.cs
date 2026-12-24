using DemaConsulting.CanvasNet.Fuzz.Targets;

namespace DemaConsulting.CanvasNet.MathMl.Tests.Fuzz;

/// <summary>
///     Replays the committed seed corpus of the <c>tex</c> fuzz target on every test run.
/// </summary>
/// <remarks>
///     The target source files of the fuzz harness (<c>fuzz/DemaConsulting.CanvasNet.Fuzz</c>) are compiled into this
///     assembly, so a defect that the fuzzer once found (kept as a <c>regression-*.seed</c> file) cannot return
///     unnoticed. See the core test project for the other targets.
/// </remarks>
public class FuzzCorpusReplayTests
{
    /// <summary>
    ///     Verifies that every input of the TeX corpus is handled by the TeX target.
    /// </summary>
    [Fact]
    public void FuzzCorpus_Replay_Tex_EveryInputIsHandled()
    {
        // Arrange - an empty corpus would replay nothing and pass vacuously
        var seeds = CorpusReplay.Seeds(CorpusReplay.TestFolder("tex"));
        Assert.NotEmpty(seeds);

        // Act - every seed is replayed, so all defects are reported at once
        var failures = CorpusReplay.Run(TexTarget.Run, seeds);

        // Assert
        Assert.True(failures.Count == 0, $"Seeds of target 'tex' that exposed a defect:{Environment.NewLine}{string.Join(Environment.NewLine, failures)}");
    }

    /// <summary>
    ///     Verifies that the TeX target handles an empty input, malformed text, and bytes that are not UTF-8.
    /// </summary>
    [Fact]
    public void FuzzCorpus_Replay_Tex_MalformedInput_IsHandled()
    {
        // Act
        var empty = Record.Exception(() => TexTarget.Run([]));
        var malformed = Record.Exception(() => TexTarget.Run("\\frac{a"u8));
        var binary = Record.Exception(() => TexTarget.Run([0xFF, 0xFE, 0x5C, 0x00, 0xC3]));

        // Assert - the documented exceptions are contained by the target
        Assert.Null(empty);
        Assert.Null(malformed);
        Assert.Null(binary);
    }
}
