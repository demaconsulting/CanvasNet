using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.Fuzz.Targets;

namespace DemaConsulting.CanvasNet.Tests.Fuzz;

/// <summary>
///     Replays the committed seed corpora of the <c>codecs</c> and <c>fonts</c> fuzz targets on every test run.
/// </summary>
/// <remarks>
///     <para>
///         The fuzz harness (<c>fuzz/DemaConsulting.CanvasNet.Fuzz</c>) drives five targets, each a real CanvasNet code
///         path, with inputs that SharpFuzz instruments and libFuzzer mutates. This class compiles the same target
///         source files into the test assembly and runs every committed input once, so a defect that the fuzzer once
///         found (kept as a <c>regression-*.seed</c> file) cannot return unnoticed, and the targets cannot silently
///         rot. Nothing here depends on SharpFuzz, libFuzzer, the network, or the clock.
///     </para>
///     <para>
///         The targets for SVG, Office, and PDF are replayed by the test projects of their own packages.
///     </para>
/// </remarks>
public class FuzzCorpusReplayTests
{
    /// <summary>
    ///     Verifies that every input of the codecs corpus is handled by the codecs target.
    /// </summary>
    [Fact]
    public void FuzzCorpus_Replay_Codecs_EveryInputIsHandled()
    {
        // Arrange - an empty corpus would replay nothing and pass vacuously
        var seeds = CorpusReplay.Seeds(CorpusReplay.TestFolder("codecs"));
        Assert.NotEmpty(seeds);

        // Act - every seed is replayed, so all defects are reported at once
        var failures = CorpusReplay.Run(CodecsTarget.Run, seeds);

        // Assert
        Assert.True(failures.Count == 0, $"Seeds of target 'codecs' that exposed a defect:{Environment.NewLine}{string.Join(Environment.NewLine, failures)}");
    }

    /// <summary>
    ///     Verifies that every input of the fonts corpus is handled by the fonts target.
    /// </summary>
    [Fact]
    public void FuzzCorpus_Replay_Fonts_EveryInputIsHandled()
    {
        // Arrange - an empty corpus would replay nothing and pass vacuously
        var seeds = CorpusReplay.Seeds(CorpusReplay.TestFolder("fonts"));
        Assert.NotEmpty(seeds);

        // Act - every seed is replayed, so all defects are reported at once
        var failures = CorpusReplay.Run(FontsTarget.Run, seeds);

        // Assert
        Assert.True(failures.Count == 0, $"Seeds of target 'fonts' that exposed a defect:{Environment.NewLine}{string.Join(Environment.NewLine, failures)}");
    }

    /// <summary>
    ///     Verifies that the codecs corpus holds at least one image of every format that the codecs target decodes, so
    ///     that no decoder is fuzzed from a mutation of another format only.
    /// </summary>
    [Fact]
    public void FuzzCorpus_Seeds_Codecs_CoverEveryFormat()
    {
        // Arrange - the format of every seed, from its signature
        var formats = CorpusReplay.Seeds(CorpusReplay.TestFolder("codecs"))
            .Select(path => ImageFormats.Detect(File.ReadAllBytes(path)))
            .Where(format => format.HasValue)
            .Select(format => format!.Value)
            .Distinct()
            .Order()
            .ToList();

        // Assert - all six formats of the decoder are present
        Assert.Equal(Enum.GetValues<ImageFormat>().Order(), formats);
    }

    /// <summary>
    ///     Verifies that the corpus replay reports an input that makes the target throw, and names the input, so that a
    ///     seed that exposes a defect fails the replay tests.
    /// </summary>
    [Fact]
    public void FuzzCorpus_Replay_TargetThrows_ReportsDefectNamingSeed()
    {
        // Arrange - a seed file, a target that handles it, and a target that throws an undocumented exception
        var seed = CorpusReplay.Seeds(CorpusReplay.TestFolder("codecs"))[0];
        FuzzTargetAction handling = _ => { };
        FuzzTargetAction throwing = _ => throw new InvalidOperationException("boom");

        // Act
        var handled = CorpusReplay.Run(handling, [seed]);
        var failed = CorpusReplay.Run(throwing, [seed]);

        // Assert - the handling target reports nothing; the throwing one names the seed and the exception
        Assert.Empty(handled);
        var failure = Assert.Single(failed);
        Assert.StartsWith(Path.GetFileName(seed), failure, StringComparison.Ordinal);
        Assert.Contains("InvalidOperationException: boom", failure, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Verifies that the codecs target handles an input that is not an image at all, and an empty input.
    /// </summary>
    [Fact]
    public void FuzzCorpus_Replay_Codecs_UnrecognizedInput_IsHandled()
    {
        // Act - neither input has an image signature
        var empty = Record.Exception(() => CodecsTarget.Run([]));
        var text = Record.Exception(() => CodecsTarget.Run("not an image"u8));

        // Assert - no exception escaped
        Assert.Null(empty);
        Assert.Null(text);
    }
}
