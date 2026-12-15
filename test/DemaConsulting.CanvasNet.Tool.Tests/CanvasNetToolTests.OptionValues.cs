using System.Text.Json;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;

namespace DemaConsulting.CanvasNet.Tool.Tests;

/// <summary>
///     System-level tests of how the commands read option values: an option name is never the value of the option
///     before it, and a value that merely starts with a dash still is one. They run the tool in-process, so that the
///     failure of a command line is examined on standard error and, with <c>--json</c>, on standard output.
/// </summary>
public partial class CanvasNetToolTests
{
    /// <summary>
    ///     Gets command lines in which a value option is followed by another option instead of its value.
    /// </summary>
    /// <returns>The command lines (without a global option) and the option that lacks its value.</returns>
    public static TheoryData<string[], string> OptionAsValueCommandLines() => new()
    {
        { ["render", "in.png", "-o", "--scale", "2"], "--output" },
        { ["compare", "a.png", "b.png", "--diff", "--tolerance", "5"], "--diff" },
        { ["montage", "a.png", "b.png", "-o", "--columns", "2"], "--output" },
        { ["inspect", "colors", "in.png", "--count", "--page", "1"], "--count" },
        { ["flatten", "in.svg", "-o", "--scale", "2"], "--output" },
        { ["resize", "in.png", "10x10", "-o", "--no-clobber"], "--output" }
    };

    /// <summary>
    ///     Test that an option name in the place of a value is reported as a missing value in the text output.
    /// </summary>
    /// <param name="args">The command line.</param>
    /// <param name="option">The option that lacks its value.</param>
    [Theory]
    [MemberData(nameof(OptionAsValueCommandLines))]
    public void CanvasNetTool_OptionFollowedByOption_ReportsMissingValue(string[] args, string option)
    {
        // Arrange: a command line whose value option is followed by another option (the inputs need not exist)

        // Act: run the command in-process
        var (exitCode, stdOut, stdErr) = ToolHost.Invoke(args);

        // Assert: exit code 1, one usage error that names the option, and nothing on standard output
        Assert.Equal(1, exitCode);
        Assert.Contains($"Error: usage-error: Option '{option}' requires a value <", stdErr);
        Assert.Contains("the next argument is the option '", stdErr);
        Assert.Equal(string.Empty, stdOut);
    }

    /// <summary>
    ///     Test that an option name in the place of a value is reported as a missing value in the JSON output.
    /// </summary>
    /// <param name="args">The command line.</param>
    /// <param name="option">The option that lacks its value.</param>
    [Theory]
    [MemberData(nameof(OptionAsValueCommandLines))]
    public void CanvasNetTool_OptionFollowedByOption_Json_ReportsUsageError(string[] args, string option)
    {
        // Arrange: the same command line with --json

        // Act: run the command in-process
        var (exitCode, stdOut, _) = ToolHost.Invoke([.. args, "--json"]);

        // Assert: exit code 1 and the failure document with the stable code and the option in the message
        Assert.Equal(1, exitCode);
        using var document = JsonDocument.Parse(stdOut.Split('\n')[0]);
        var error = document.RootElement.GetProperty("error");
        Assert.Equal("usage-error", error.GetProperty("code").GetString());
        Assert.StartsWith($"Option '{option}' requires a value <", error.GetProperty("message").GetString());
    }

    /// <summary>
    ///     Test that a value that starts with a dash, such as a negative number, is still accepted by the commands.
    /// </summary>
    [Fact]
    public void CanvasNetTool_NegativeNumberValues_AreAccepted()
    {
        // Arrange: a 3 x 2 image
        using var directory = new TempDirectory();
        var surface = new Surface(3, 2);
        surface.Clear(new Rgba32(10, 20, 30, 255));
        var input = SavePng(surface, directory.Combine("in.png"));
        var output = directory.Combine("out.png");

        // Act: rotate by a negative angle and lower the brightness by a negative amount, as one pipeline
        var (exitCode, _, stdErr) = ToolHost.Invoke("render", input, "--rotate", "-90", "--brightness", "-10", "-o", output);

        // Assert: both negative values were read; the quarter turn swaps the sides
        Assert.Equal(0, exitCode);
        Assert.Equal(string.Empty, stdErr);
        using var rotated = PngCodec.Load(output);
        Assert.Equal((2, 3), (rotated.Width, rotated.Height));
        Assert.Equal(new Rgba32(0, 10, 20, 255), rotated[0, 0]);
    }

    /// <summary>
    ///     Gets command lines in which a single-value option is given twice (by one name, or by its name and alias).
    /// </summary>
    /// <returns>The command lines (without a global option) and the option that was repeated.</returns>
    public static TheoryData<string[], string> RepeatedOptionCommandLines() => new()
    {
        { ["render", "in.png", "-o", "a.png", "-o", "b.png"], "--output" },
        { ["render", "in.png", "-o", "a.png", "--output", "b.png"], "--output" },
        { ["render", "in.png", "--scale", "2", "--scale", "3", "-o", "a.png"], "--scale" },
        { ["render", "in.png", "--filter", "area", "--filter", "nearest", "-o", "a.png"], "--filter" },
        { ["compare", "a.png", "b.png", "--tolerance", "1", "--tolerance", "2"], "--tolerance" },
        { ["montage", "a.png", "b.png", "-o", "s.png", "--columns", "2", "--columns", "3"], "--columns" },
        { ["inspect", "colors", "in.png", "--count", "1", "--count", "2"], "--count" },
        { ["flatten", "in.svg", "-o", "a.svg", "--output", "b.svg"], "--output" }
    };

    /// <summary>
    ///     Test that a single-value option given more than once is reported in the text output.
    /// </summary>
    /// <param name="args">The command line.</param>
    /// <param name="option">The option that was repeated.</param>
    [Theory]
    [MemberData(nameof(RepeatedOptionCommandLines))]
    public void CanvasNetTool_RepeatedSingleValueOption_ReportsUsageError(string[] args, string option)
    {
        // Arrange: a command line that gives a single-value option twice (the inputs need not exist)

        // Act: run the command in-process
        var (exitCode, stdOut, stdErr) = ToolHost.Invoke(args);

        // Assert: exit code 1, one usage error that names the option, and nothing on standard output
        Assert.Equal(1, exitCode);
        Assert.Contains($"Error: usage-error: Option '{option}' was given more than once.", stdErr);
        Assert.Equal(string.Empty, stdOut);
    }

    /// <summary>
    ///     Test that a single-value option given more than once is reported in the JSON output.
    /// </summary>
    /// <param name="args">The command line.</param>
    /// <param name="option">The option that was repeated.</param>
    [Theory]
    [MemberData(nameof(RepeatedOptionCommandLines))]
    public void CanvasNetTool_RepeatedSingleValueOption_Json_ReportsUsageError(string[] args, string option)
    {
        // Arrange: the same command line with --json

        // Act: run the command in-process
        var (exitCode, stdOut, _) = ToolHost.Invoke([.. args, "--json"]);

        // Assert: exit code 1 and the failure document with the stable code and the option in the message
        Assert.Equal(1, exitCode);
        using var document = JsonDocument.Parse(stdOut.Split('\n')[0]);
        var error = document.RootElement.GetProperty("error");
        Assert.Equal("usage-error", error.GetProperty("code").GetString());
        Assert.Equal($"Option '{option}' was given more than once.", error.GetProperty("message").GetString());
    }

    /// <summary>
    ///     Test that repeatable options still work: the pipeline steps run in the order written and a folder option
    ///     may name several folders.
    /// </summary>
    [Fact]
    public void CanvasNetTool_RepeatableOptions_MayBeGivenMoreThanOnce()
    {
        // Arrange: a 4 x 4 image and two folders
        using var directory = new TempDirectory();
        var input = SavePng(new Surface(4, 4), directory.Combine("in.png"));
        var output = directory.Combine("out.png");
        var (first, second) = (directory.Combine("a"), directory.Combine("b"));
        Directory.CreateDirectory(first);
        Directory.CreateDirectory(second);

        // Act: crop twice (each crop applies to the result of the one before) with two allowed folders
        var (exitCode, _, stdErr) = ToolHost.Invoke(
            "render", input, "--crop", "3x3", "--crop", "2x2", "--allow-root", first, "--allow-root", second, "-o", output);

        // Assert: both crops were applied
        Assert.Equal(0, exitCode);
        Assert.Equal(string.Empty, stdErr);
        using var cropped = PngCodec.Load(output);
        Assert.Equal((2, 2), (cropped.Width, cropped.Height));
    }
}
