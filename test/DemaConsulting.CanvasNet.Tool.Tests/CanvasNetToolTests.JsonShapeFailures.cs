using DemaConsulting.CanvasNet.Tool.Commands;
using static DemaConsulting.CanvasNet.Tool.Tests.JsonShape;
using static DemaConsulting.CanvasNet.Tool.Tests.ToolJsonShapes;

namespace DemaConsulting.CanvasNet.Tool.Tests;

/// <summary>
///     System-level tests that pin the shape of the failure documents of the CanvasNet Tool: the envelope with
///     <c>ok</c> false, the <c>error</c> object with its stable code, message, and optional hint, and the result fields
///     of a failed comparison.
/// </summary>
public partial class CanvasNetToolTests
{
    /// <summary>
    ///     Gets the names of the commands of the tool, for the theories that run each.
    /// </summary>
    public static TheoryData<string> CommandNames => new(CommandRegistry.CreateDefault().Commands.Select(c => c.Name));

    /// <summary>
    ///     Test that an unknown option of every command is a usage error in the failure document of that
    ///     command, with a hint.
    /// </summary>
    /// <param name="command">The canonical name of the command.</param>
    [Theory]
    [MemberData(nameof(CommandNames))]
    public void CanvasNetTool_JsonShape_UnknownOption_IsAUsageErrorDocument(string command)
    {
        // Arrange / Act: run the command with an option it does not have
        var (exitCode, stdOut, _) = ToolHost.Invoke(command, "--no-such-option", "--json");
        using var document = ParseSingleDocument(stdOut);

        // Assert: exit code 1 and a failure document of the command with the stable code usage-error
        Assert.Equal(1, exitCode);
        Failure(command).AssertMatches(document.RootElement, $"{command} failure");
        var error = document.RootElement.GetProperty("error");
        Assert.Equal("usage-error", error.GetProperty("code").GetString());
        Assert.True(error.TryGetProperty("hint", out _), "A usage error carries a hint.");
    }

    /// <summary>
    ///     Test that a command that is given a file that does not exist reports <c>input-not-found</c> in its failure
    ///     document.
    /// </summary>
    /// <param name="command">The canonical name of the command.</param>
    /// <param name="subcommand">The subcommand, or an empty string for none.</param>
    [Theory]
    [InlineData("info", "")]
    [InlineData("render", "")]
    [InlineData("crop", "")]
    [InlineData("resize", "")]
    [InlineData("rotate", "")]
    [InlineData("flip", "")]
    [InlineData("pad", "")]
    [InlineData("compare", "")]
    [InlineData("montage", "")]
    [InlineData("inspect", "colors")]
    [InlineData("inspect", "pixel")]
    [InlineData("flatten", "")]
    public void CanvasNetTool_JsonShape_MissingInput_IsAnInputNotFoundDocument(string command, string subcommand)
    {
        // Arrange: a file that does not exist, and the operands each command needs besides it
        using var directory = new TempDirectory();
        var missing = directory.Combine("missing.png");
        var output = directory.Combine("out.png");
        string[] operands = command switch
        {
            "crop" => [missing, "0,0,2,2", "-o", output],
            "resize" => [missing, "4x4", "-o", output],
            "rotate" => [missing, "90", "-o", output],
            "flip" => [missing, "h", "-o", output],
            "pad" => [missing, "2", "-o", output],
            "compare" => [missing, missing],
            "montage" => [missing, "-o", output],
            "render" or "flatten" => [missing, "-o", output],
            _ => subcommand == "pixel" ? [missing, "1,1"] : [missing]
        };
        string[] args = subcommand.Length > 0 ? [command, subcommand, .. operands, "--json"] : [command, .. operands, "--json"];

        // Act
        var (exitCode, stdOut, _) = ToolHost.Invoke(args);
        using var document = ParseSingleDocument(stdOut);

        // Assert: exit code 1 and the failure document of the command with the code and a hint
        Assert.Equal(1, exitCode);
        Failure(command).AssertMatches(document.RootElement, $"{command} failure");
        Assert.Equal("input-not-found", document.RootElement.GetProperty("error").GetProperty("code").GetString());
    }

    /// <summary>
    ///     Test that a missing operand is a usage error in the failure document, for a command that names it.
    /// </summary>
    [Fact]
    public void CanvasNetTool_JsonShape_MissingOperand_IsAUsageErrorDocument()
    {
        // Arrange / Act: run render and pad without the operands they need
        var (renderExit, render, _) = ToolHost.Invoke("render", "--json");
        var (padExit, pad, _) = ToolHost.Invoke("pad", "--json");
        using var renderDocument = ParseSingleDocument(render);
        using var padDocument = ParseSingleDocument(pad);

        // Assert: both are usage errors of their command
        Assert.Equal(1, renderExit);
        Assert.Equal(1, padExit);
        Failure("render").AssertMatches(renderDocument.RootElement, "render failure");
        Failure("pad").AssertMatches(padDocument.RootElement, "pad failure");
        Assert.Equal("usage-error", renderDocument.RootElement.GetProperty("error").GetProperty("code").GetString());
        Assert.Equal("usage-error", padDocument.RootElement.GetProperty("error").GetProperty("code").GetString());
    }

    /// <summary>
    ///     Test that an existing output with <c>--no-clobber</c> is the stable error <c>output-exists</c>.
    /// </summary>
    [Fact]
    public void CanvasNetTool_JsonShape_ExistingOutput_IsAnOutputExistsDocument()
    {
        // Arrange: an input and an output that exists
        using var directory = new TempDirectory();
        var input = FixtureFactory.WriteSource(directory.Path, "png");
        var output = directory.Combine("out.png");
        File.WriteAllText(output, "taken");

        // Act: render with --no-clobber
        var (exitCode, stdOut, _) = ToolHost.Invoke("render", input, "-o", output, "--no-clobber", "--json");
        using var document = ParseSingleDocument(stdOut);

        // Assert: the failure document names the code and carries the hint
        Assert.Equal(1, exitCode);
        Failure("render").AssertMatches(document.RootElement, "render failure");
        Assert.Equal("output-exists", document.RootElement.GetProperty("error").GetProperty("code").GetString());
        Assert.True(document.RootElement.GetProperty("error").TryGetProperty("hint", out _));
    }

    /// <summary>
    ///     Test that a comparison that misses a threshold writes a failure document that still carries the fields of the
    ///     comparison.
    /// </summary>
    [Fact]
    public void CanvasNetTool_JsonShape_CompareThresholdFailed_CarriesTheComparison()
    {
        // Arrange / Act / Assert: run a comparison that cannot meet its threshold and check the failure document
        RunCompareThresholdFailed();
    }

    /// <summary>
    ///     Runs a comparison of two pictures that differ against a threshold they cannot meet, and asserts that the failure
    ///     document has the shape of a failure and of a comparison.
    /// </summary>
    private static void RunCompareThresholdFailed()
    {
        // Arrange: two pictures that differ, and a threshold that they cannot meet
        using var directory = new TempDirectory();
        var a = FixtureFactory.WriteSource(directory.Path, "png");
        var b = Copy(directory, "gradient-100x70.jp2");

        // Act
        var (exitCode, stdOut, _) = ToolHost.Invoke("compare", a, b, "--resize-to", "a", "--threshold", "ssim=0.999999", "--json");
        using var document = ParseSingleDocument(stdOut);

        // Assert: a failure document of compare, with the comparison, and the check that failed
        Assert.Equal(1, exitCode);
        AllOf(Failure("compare"), Compare).AssertMatches(document.RootElement, "compare threshold failure");
        Assert.Equal("threshold-failed", document.RootElement.GetProperty("error").GetProperty("code").GetString());
        Assert.False(document.RootElement.GetProperty("thresholds").GetProperty("passed").GetBoolean());
    }

    /// <summary>
    ///     Test that a Pandoc filter shim of another protocol is a failure document of <c>pandoc-filter</c>.
    /// </summary>
    [Fact]
    public void CanvasNetTool_JsonShape_PandocFilterProtocolMismatch_IsAUsageErrorDocument()
    {
        // Arrange / Act: a shim of a protocol that this tool does not speak
        var (exitCode, stdOut, _) = ToolHost.Invoke("pandoc-filter", "--protocol", "0", "--filter-path", "filters/canvasnet.lua", "--json");
        using var document = ParseSingleDocument(stdOut);

        // Assert
        Assert.Equal(1, exitCode);
        Failure("pandoc-filter").AssertMatches(document.RootElement, "pandoc-filter failure");
        Assert.Equal("usage-error", document.RootElement.GetProperty("error").GetProperty("code").GetString());
    }

    /// <summary>
    ///     Test that an unknown command is a usage error, and that a bad global option, which fails before any command is
    ///     selected, has a <c>null</c> command and no hint.
    /// </summary>
    [Fact]
    public void CanvasNetTool_JsonShape_UnknownCommandAndBadGlobalOption_AreUsageErrorDocuments()
    {
        // Arrange / Act / Assert: run both failures and check their documents
        RunUnknownCommandAndBadGlobalOption();
    }

    /// <summary>
    ///     Runs an unknown command and a bad global option with <c>--json</c> and asserts their failure documents.
    /// </summary>
    private static void RunUnknownCommandAndBadGlobalOption()
    {
        // Arrange / Act
        var (unknownExit, unknown, _) = ToolHost.Invoke("--json", "frobnicate");
        var (globalExit, global, _) = ToolHost.Invoke("--json", "--no-such-option");
        using var unknownDocument = ParseSingleDocument(unknown);
        using var globalDocument = ParseSingleDocument(global);

        // Assert: both are failure documents with the stable code; the second names no command
        Assert.Equal(1, unknownExit);
        AnyFailure.AssertMatches(unknownDocument.RootElement, "unknown command failure");
        Assert.Equal("frobnicate", unknownDocument.RootElement.GetProperty("command").GetString());
        Assert.Equal("usage-error", unknownDocument.RootElement.GetProperty("error").GetProperty("code").GetString());
        Assert.Equal(1, globalExit);
        Failure(null).AssertMatches(globalDocument.RootElement, "global option failure");
        Assert.Equal("usage-error", globalDocument.RootElement.GetProperty("error").GetProperty("code").GetString());
    }

    /// <summary>
    ///     Test that the failure document has no exit code and no <c>kind</c>, and that the exit code of a failure is 1.
    /// </summary>
    [Fact]
    public void CanvasNetTool_JsonShape_FailureDocument_HasNoExitCodeAndNoKind()
    {
        // Arrange / Act
        var (exitCode, stdOut, _) = ToolHost.Invoke("info", "missing-file.png", "--json");
        using var document = ParseSingleDocument(stdOut);

        // Assert: the exit code is the process's, not a field
        Assert.Equal(1, exitCode);
        Assert.False(document.RootElement.TryGetProperty("exitCode", out _));
        Assert.False(document.RootElement.TryGetProperty("kind", out _));
    }
}
