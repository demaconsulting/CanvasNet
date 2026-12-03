namespace DemaConsulting.CanvasNet.Tool.Tests;

/// <summary>
///     Runs <see cref="Validation.Run"/> once in-process and shares the outcome with the tests that read it.
/// </summary>
/// <remarks>
///     A self-validation run executes every self-test of the tool, which makes it the slowest thing the unit tests of
///     <see cref="Validation"/> do. The tests of the summary, of each self-test's result and record, and of the order of
///     the self-tests only read the outcome of a run with a TRX results file and normal (not silent) output, so they
///     share this one run instead of starting one each. The test of the TRX results file keeps its own silent run,
///     because it covers writing the results file while console output is suppressed. The run starts the first time a
///     test reads it, so a filtered test run that selects none of those tests never pays for it. Standard output is
///     captured while it runs, which is safe because every user of this fixture is in the "Sequential" collection.
///     The results file is written into a folder that does not exist before the run, so the run also shows that the
///     folder of the results file is created; that folder is deleted when the fixture is disposed.
/// </remarks>
public sealed class ValidationRunFixture : IDisposable
{
    /// <summary>
    ///     The outcome of the run, computed on first use.
    /// </summary>
    private readonly Lazy<(int ExitCode, string StdOut)> _run;

    /// <summary>
    ///     Initializes a new instance of the <see cref="ValidationRunFixture"/> class without starting the run.
    /// </summary>
    public ValidationRunFixture()
    {
        ResultsFolder = Path.Combine(Path.GetTempPath(), $"canvasnet_validation_test_{Guid.NewGuid()}");
        ResultsFile = Path.Combine(ResultsFolder, "results", "validation.trx");
        _run = new Lazy<(int ExitCode, string StdOut)>(Run);
    }

    /// <summary>
    ///     Gets the folder that holds the results file; it does not exist until the run creates it.
    /// </summary>
    public string ResultsFolder { get; }

    /// <summary>
    ///     Gets the path of the TRX results file that the run writes, in a sub folder of <see cref="ResultsFolder"/>.
    /// </summary>
    public string ResultsFile { get; }

    /// <summary>
    ///     Gets the exit code of the context after the run, running the self-validation first if it has not run yet.
    /// </summary>
    public int ExitCode => _run.Value.ExitCode;

    /// <summary>
    ///     Gets the standard output of the run, running the self-validation first if it has not run yet.
    /// </summary>
    public string StdOut => _run.Value.StdOut;

    /// <summary>
    ///     Deletes the folder of the results file of the run, if it was created.
    /// </summary>
    public void Dispose()
    {
        if (Directory.Exists(ResultsFolder))
        {
            Directory.Delete(ResultsFolder, recursive: true);
        }
    }

    /// <summary>
    ///     Runs the self-validation with a TRX results file and normal output, capturing standard output.
    /// </summary>
    /// <returns>The exit code of the context and the captured standard output.</returns>
    private (int ExitCode, string StdOut) Run()
    {
        // A context that is not silent, so the summary and the self-test lines reach standard output
        using var context = Context.Create(["--results", ResultsFile]);

        // Run every self-test once and keep what the readers need
        var (stdOut, _) = ToolHost.Capture(() => Validation.Run(context));
        return (context.ExitCode, stdOut);
    }
}
