namespace DemaConsulting.CanvasNet.Fuzz.Targets;

/// <summary>
///     Reads the committed seed corpora of the fuzz targets and replays them without a fuzzer.
/// </summary>
/// <remarks>
///     <para>
///         The fuzz harness and the unit tests share this class (the test projects compile the source file into
///         their assembly), so the behavior that the tests verify is the behavior of the <c>replay</c> command of
///         the harness. Seeds are the files of <c>fuzz/corpus/{target}</c>; the tests find them next to the test
///         assembly in <c>Fuzz/Corpus/{target}</c>. A file that libFuzzer saved for a crash, a hang, or an
///         out-of-memory input becomes a regression test by being committed there as
///         <c>regression-{id}.seed</c>.
///     </para>
///     <para>
///         The replay enforces no time limit: tests of this repository never depend on the clock. A hang is found
///         by the <c>-timeout</c> of the libFuzzer driver, and a saved <c>timeout-*</c> artifact is replayed in a
///         process of its own with <c>replay</c>.
///     </para>
/// </remarks>
internal static class CorpusReplay
{
    /// <summary>
    ///     Gets the seed files of a target in ordinal order.
    /// </summary>
    /// <param name="folder">The folder that holds the seed files of the target.</param>
    /// <returns>The paths of the seed files; empty when the folder does not exist.</returns>
    internal static IReadOnlyList<string> Seeds(string folder)
    {
        return Directory.Exists(folder)
            ? [.. Directory.EnumerateFiles(folder, "*.seed").Order(StringComparer.Ordinal)]
            : [];
    }

    /// <summary>
    ///     Gets the folder that holds the seeds of a target next to the test assembly.
    /// </summary>
    /// <param name="target">The name of the target.</param>
    /// <returns>The path of the corpus folder of the target.</returns>
    internal static string TestFolder(string target)
    {
        return Path.Combine(AppContext.BaseDirectory, "Fuzz", "Corpus", target);
    }

    /// <summary>
    ///     Runs every input once through a target and reports each input that exposed a defect.
    /// </summary>
    /// <param name="action">The target.</param>
    /// <param name="paths">The paths of the input files.</param>
    /// <returns>One description (the file name, the exception type, and its message) per defect found.</returns>
    internal static IReadOnlyList<string> Run(FuzzTargetAction action, IEnumerable<string> paths)
    {
        var failures = new List<string>();
        foreach (var path in paths)
        {
            var failure = RunOne(action, path);
            if (failure != null)
            {
                failures.Add(failure);
            }
        }

        return failures;
    }

    /// <summary>
    ///     Runs one input through a target.
    /// </summary>
    /// <param name="action">The target.</param>
    /// <param name="path">The path of the input file.</param>
    /// <returns>A description of the defect the input exposed, or null when the target handled it.</returns>
    internal static string? RunOne(FuzzTargetAction action, string path)
    {
        var data = File.ReadAllBytes(path);
        try
        {
            action(data);
            return null;
        }
        catch (Exception ex)
        {
            // Every exception that escapes a target is a finding; the stack trace says where it came from
            return $"{Path.GetFileName(path)}: {ex}";
        }
    }
}
