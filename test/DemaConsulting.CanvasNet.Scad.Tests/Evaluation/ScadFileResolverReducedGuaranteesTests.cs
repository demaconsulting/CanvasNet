using DemaConsulting.CanvasNet.Files;
using DemaConsulting.CanvasNet.Scad.Evaluation;
using static DemaConsulting.CanvasNet.Scad.Tests.Evaluation.ScadResolverTestSupport;

namespace DemaConsulting.CanvasNet.Scad.Tests.Evaluation;

/// <summary>
///     Unit tests of the warning <see cref="ScadDiagnosticCodes.IncludeReducedGuarantees"/>: an <c>include</c> or
///     <c>use</c> file that the file engine read with reduced guarantees (a file on a network share that a roots policy
///     accepted) is used and reported at the directive, and a file read from a local folder is not reported. CI has no
///     network share, so the internal seam of the engine makes every file report reduced guarantees.
/// </summary>
public class ScadFileResolverReducedGuaranteesTests
{
    /// <summary>
    ///     Validates that an include and a use of a file read with reduced guarantees are used and each is the one warning
    ///     with the code <see cref="ScadDiagnosticCodes.IncludeReducedGuarantees"/>, located at its directive, naming the
    ///     file as written and no host directory.
    /// </summary>
    [Fact]
    public void ScadFileResolverReducedGuarantees_Load_IncludeAndUse_AreWarnedAtTheirDirectives()
    {
        // Arrange: two files under the base directory, and the seam that reports every read as reduced
        using var directory = new ScadTempDirectory();
        directory.Write("inc.scad", "a = 1;\n");
        directory.Write("lib.scad", "module m() {}\n");
        var options = new ScadOpenOptions { BaseDirectory = directory.Path };
        var sink = new ScadEvaluationSink(ScadLimits.Default);
        using var seam = FileOpenHooks.ScopedReducedGuarantees();

        // Act
        var unit = Load("include <inc.scad>\nuse <lib.scad>\n", options, sink: sink);

        // Assert
        Assert.Equal(["a"], AssignmentNames(unit));
        Assert.Equal(
            [ScadDiagnosticCodes.IncludeReducedGuarantees, ScadDiagnosticCodes.IncludeReducedGuarantees],
            sink.Diagnostics.Select(d => d.Code));
        Assert.Equal([1, 2], sink.Diagnostics.Select(d => d.Location.Line));
        Assert.Contains("Include file 'inc.scad' was read with reduced guarantees (network or unknown file system)", sink.Diagnostics[0].Message, StringComparison.Ordinal);
        Assert.DoesNotContain(directory.Path, sink.Diagnostics[0].Message, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     Validates that the same include read from a local folder is not reported.
    /// </summary>
    [Fact]
    public void ScadFileResolverReducedGuarantees_Load_LocalFile_HasNoWarning()
    {
        // Arrange
        using var directory = new ScadTempDirectory();
        directory.Write("inc.scad", "a = 1;\n");
        var sink = new ScadEvaluationSink(ScadLimits.Default);

        // Act
        var unit = Load("include <inc.scad>\n", new ScadOpenOptions { BaseDirectory = directory.Path }, sink: sink);

        // Assert
        Assert.Equal(["a"], AssignmentNames(unit));
        Assert.Empty(sink.Diagnostics);
    }
}
