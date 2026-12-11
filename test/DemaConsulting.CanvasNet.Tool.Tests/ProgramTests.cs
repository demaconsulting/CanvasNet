using DemaConsulting.CanvasNet.Tool.Commands;

namespace DemaConsulting.CanvasNet.Tool.Tests;

/// <summary>
///     Unit tests for the Program class.
/// </summary>
[Collection("Sequential")]
public class ProgramTests
{
    /// <summary>
    ///     Runs <see cref="Program.Run(Context, CommandRegistry)"/> for the given arguments and captures the output.
    /// </summary>
    /// <param name="registry">The command registry to dispatch against.</param>
    /// <param name="args">The command-line arguments.</param>
    /// <returns>The exit code of the context and the captured standard output.</returns>
    private static (int ExitCode, string StdOut) RunProgram(CommandRegistry registry, params string[] args)
    {
        var (exitCode, stdOut, _) = ToolHost.Capture(() =>
        {
            using var context = Context.Create(args);
            Program.Run(context, registry);
            return context.ExitCode;
        });
        return (exitCode, stdOut);
    }

    /// <summary>
    ///     Test that Run with version flag displays version only.
    /// </summary>
    [Fact]
    public void Program_Run_WithVersionFlag_DisplaysVersionOnly()
    {
        // Arrange: a default registry
        var registry = CommandRegistry.CreateDefault();

        // Act: run with the version flag
        var (exitCode, output) = RunProgram(registry, "--version");

        // Assert: only the version is printed - no banner
        Assert.Contains(Program.Version, output);
        Assert.DoesNotContain("Copyright", output);
        Assert.DoesNotContain("CanvasNet Tool version", output);
        Assert.Equal(0, exitCode);
    }

    /// <summary>
    ///     Test that Run with short version flag -v displays version.
    /// </summary>
    [Fact]
    public void Program_Run_WithShortVersionFlag_DisplaysVersion()
    {
        // Arrange: a default registry
        var registry = CommandRegistry.CreateDefault();

        // Act: run with the short version flag
        var (exitCode, output) = RunProgram(registry, "-v");

        // Assert: the version is printed
        Assert.Contains(Program.Version, output);
        Assert.Equal(0, exitCode);
    }

    /// <summary>
    ///     Test that Run with help flag displays usage information.
    /// </summary>
    [Fact]
    public void Program_Run_WithHelpFlag_DisplaysUsageInformation()
    {
        // Arrange: a default registry
        var registry = CommandRegistry.CreateDefault();

        // Act: run with the help flag
        var (exitCode, output) = RunProgram(registry, "--help");

        // Assert: the banner and the usage information are printed
        Assert.Contains("CanvasNet Tool version", output);
        Assert.Contains("Usage:", output);
        Assert.Contains("Options:", output);
        Assert.Contains("--version", output);
        Assert.Contains("--help", output);
        Assert.Equal(0, exitCode);
    }

    /// <summary>
    ///     Test that Run with short help flag -h displays usage.
    /// </summary>
    [Fact]
    public void Program_Run_WithShortHelpFlag_DisplaysUsage()
    {
        // Arrange: a default registry
        var registry = CommandRegistry.CreateDefault();

        // Act: run with the short help flag
        var (exitCode, output) = RunProgram(registry, "-h");

        // Assert: the usage information is printed
        Assert.Contains("Usage:", output);
        Assert.Contains("Options:", output);
        Assert.Equal(0, exitCode);
    }

    /// <summary>
    ///     Test that Run with short help flag -? displays usage.
    /// </summary>
    [Fact]
    public void Program_Run_WithQuestionMarkFlag_DisplaysUsage()
    {
        // Arrange: a default registry
        var registry = CommandRegistry.CreateDefault();

        // Act: run with the question-mark help flag
        var (exitCode, output) = RunProgram(registry, "-?");

        // Assert: the usage information is printed
        Assert.Contains("Usage:", output);
        Assert.Contains("Options:", output);
        Assert.Equal(0, exitCode);
    }

    /// <summary>
    ///     Test that Run with help flag and a command name displays the help of that command.
    /// </summary>
    [Fact]
    public void Program_Run_WithCommandAndHelpFlag_DisplaysCommandHelp()
    {
        // Arrange: a registry with one command
        var registry = new CommandRegistry();
        registry.Register(new TestCommand("greet"));

        // Act: ask for help on the command, with the flag after the command name
        var (exitCode, output) = RunProgram(registry, "greet", "--help");

        // Assert: the command's own usage and options are shown, and the command did not run
        Assert.Contains("Usage: canvasnet greet <input> [options]", output);
        Assert.Contains("--flag", output);
        Assert.Contains("Summary of greet", output);
        Assert.Equal(0, exitCode);
    }

    /// <summary>
    ///     Test that Run with the help flag and --json writes the JSON help without the banner.
    /// </summary>
    [Fact]
    public void Program_Run_WithHelpAndJson_WritesJsonWithoutBanner()
    {
        // Arrange: a default registry
        var registry = CommandRegistry.CreateDefault();

        // Act: ask for the top-level help and for the help of a topic, as JSON
        var (exitCode, output) = RunProgram(registry, "--help", "--json");
        var (topicExit, topicOutput) = RunProgram(registry, "scad", "--json", "--help");

        // Assert: each output is exactly one JSON document, so the banner was not printed
        Assert.Equal(0, exitCode);
        Assert.Equal(0, topicExit);
        Assert.DoesNotContain("CanvasNet Tool version", output);
        using var index = System.Text.Json.JsonDocument.Parse(output);
        Assert.Equal("index", index.RootElement.GetProperty("kind").GetString());
        using var topic = System.Text.Json.JsonDocument.Parse(topicOutput);
        Assert.Equal("card", topic.RootElement.GetProperty("kind").GetString());
        Assert.Equal("scad", topic.RootElement.GetProperty("id").GetString());
    }

    /// <summary>
    ///     Test that Run with validate flag runs validation.
    /// </summary>
    [Fact]
    public void Program_Run_WithValidateFlag_RunsValidation()
    {
        // Arrange: a default registry
        var registry = CommandRegistry.CreateDefault();

        // Act: run with the validate flag
        var (exitCode, output) = RunProgram(registry, "--validate");

        // Assert: the self-validation summary is printed and succeeds
        Assert.Contains("Total Tests:", output);
        Assert.Equal(0, exitCode);
    }

    /// <summary>
    ///     Test that Run with no arguments displays the banner and a usage hint.
    /// </summary>
    [Fact]
    public void Program_Run_NoArguments_DisplaysBannerAndUsageHint()
    {
        // Arrange: a default registry
        var registry = CommandRegistry.CreateDefault();

        // Act: run with an empty command line
        var (exitCode, output) = RunProgram(registry);

        // Assert: the banner and the hint are printed and the exit code is success
        Assert.Contains("CanvasNet Tool version", output);
        Assert.Contains("Copyright", output);
        Assert.Contains("Usage: canvasnet <command> [options] (try --help)", output);
        Assert.Equal(0, exitCode);
    }

    /// <summary>
    ///     Test that Run with a command name dispatches to the registered command.
    /// </summary>
    [Fact]
    public void Program_Run_WithCommand_DispatchesToRegisteredCommand()
    {
        // Arrange: a registry with a command that writes a line
        var command = new TestCommand("greet", (context, _) => context.WriteLine("hello from greet"));
        var registry = new CommandRegistry();
        registry.Register(command);

        // Act: run with the command name and one argument
        var (exitCode, output) = RunProgram(registry, "greet", "input.png");

        // Assert: the command ran with its argument and its output is shown
        Assert.Contains("hello from greet", output);
        Assert.Equal(new[] { "input.png" }, command.ReceivedArguments);
        Assert.Equal(0, exitCode);
    }

    /// <summary>
    ///     Test that Run with a command name prints nothing but the command's own output.
    /// </summary>
    [Fact]
    public void Program_Run_WithCommand_DoesNotPrintBanner()
    {
        // Arrange: a registry with a command that writes nothing
        var registry = new CommandRegistry();
        registry.Register(new TestCommand("quiet"));

        // Act: run the command
        var (exitCode, output) = RunProgram(registry, "quiet");

        // Assert: no banner, no copyright, no output at all
        Assert.Equal(string.Empty, output);
        Assert.Equal(0, exitCode);
    }

    /// <summary>
    ///     Test that version property returns non-empty version string.
    /// </summary>
    [Fact]
    public void Program_Version_ReturnsNonEmptyString()
    {
        // Act: read the version
        var version = Program.Version;

        // Assert: it is non-empty
        Assert.False(string.IsNullOrWhiteSpace(version));
    }

    /// <summary>
    ///     Test that Main with invalid arguments returns non-zero exit code.
    /// </summary>
    [Fact]
    public void Program_Main_WithInvalidArgs_ReturnsNonZeroExitCode()
    {
        // Arrange: (none)

        // Act: invoke Main with an invalid argument, capturing the error output
        var (result, _, stdErr) = ToolHost.Capture(() => Program.Main(["--invalid-argument"]));

        // Assert: invalid arguments produce exit code 1 and name the argument
        Assert.Equal(1, result);
        Assert.Contains("Error: Unsupported argument '--invalid-argument'", stdErr);
    }

    /// <summary>
    ///     Test that Execute returns zero for a successful command.
    /// </summary>
    [Fact]
    public void Program_Execute_SuccessfulCommand_ReturnsZero()
    {
        // Arrange: a registry with a command that succeeds
        var registry = new CommandRegistry();
        registry.Register(new TestCommand("ok"));

        // Act: execute the command
        var (exitCode, _, stdErr) = ToolHost.Invoke(registry, "ok");

        // Assert: success, nothing on standard error
        Assert.Equal(0, exitCode);
        Assert.Equal(string.Empty, stdErr);
    }

    /// <summary>
    ///     Test that Execute reports an unknown command and returns one.
    /// </summary>
    [Fact]
    public void Program_Execute_UnknownCommand_ReturnsOneWithUsageError()
    {
        // Arrange: an empty registry
        var registry = new CommandRegistry();

        // Act: execute an unknown command
        var (exitCode, _, stdErr) = ToolHost.Invoke(registry, "bogus");

        // Assert: exit code 1 and a usage error naming the command
        Assert.Equal(1, exitCode);
        Assert.Contains("Error: usage-error: Unknown command 'bogus'.", stdErr);
    }

    /// <summary>
    ///     Test that Execute reports the code, message, and hint of a ToolException.
    /// </summary>
    [Fact]
    public void Program_Execute_ToolException_ReportsCodeMessageAndHint()
    {
        // Arrange: a command that throws a ToolException with a hint
        var registry = new CommandRegistry();
        registry.Register(new TestCommand(
            "fail",
            (_, _) => throw new ToolException(ErrorCodes.OutputExists, "Output 'a.png' exists.", "Remove --no-clobber.")));

        // Act: execute the command
        var (exitCode, _, stdErr) = ToolHost.Invoke(registry, "fail");

        // Assert: exit code 1; the error line carries the code, the hint is on its own line
        Assert.Equal(1, exitCode);
        Assert.Equal(
            $"Error: output-exists: Output 'a.png' exists.{Environment.NewLine}Hint: Remove --no-clobber.{Environment.NewLine}",
            stdErr);
    }

    /// <summary>
    ///     Test that Execute reports a ToolException without a hint on a single line.
    /// </summary>
    [Fact]
    public void Program_Execute_ToolExceptionWithoutHint_ReportsSingleLine()
    {
        // Arrange: a command that throws a ToolException with no hint
        var registry = new CommandRegistry();
        registry.Register(new TestCommand(
            "fail",
            (_, _) => throw new ToolException(ErrorCodes.OperationFailed, "It failed.")));

        // Act: execute the command
        var (exitCode, _, stdErr) = ToolHost.Invoke(registry, "fail");

        // Assert: exit code 1 and exactly one error line
        Assert.Equal(1, exitCode);
        Assert.Equal($"Error: operation-failed: It failed.{Environment.NewLine}", stdErr);
    }

    /// <summary>
    ///     Test that Execute reports an InvalidOperationException by message only.
    /// </summary>
    [Fact]
    public void Program_Execute_InvalidOperationException_ReportsMessageOnly()
    {
        // Arrange: a command that throws a plain InvalidOperationException
        var registry = new CommandRegistry();
        registry.Register(new TestCommand("fail", (_, _) => throw new InvalidOperationException("bad state")));

        // Act: execute the command
        var (exitCode, _, stdErr) = ToolHost.Invoke(registry, "fail");

        // Assert: exit code 1 and the template-style message line
        Assert.Equal(1, exitCode);
        Assert.Equal($"Error: bad state{Environment.NewLine}", stdErr);
    }

    /// <summary>
    ///     Test that Execute reports an ArgumentException by message only.
    /// </summary>
    [Fact]
    public void Program_Execute_ArgumentException_ReportsMessageOnly()
    {
        // Arrange: a command that throws a plain ArgumentException
        var registry = new CommandRegistry();
        registry.Register(new TestCommand("fail", (_, _) => throw new ArgumentException("bad argument")));

        // Act: execute the command
        var (exitCode, _, stdErr) = ToolHost.Invoke(registry, "fail");

        // Assert: exit code 1 and the template-style message line
        Assert.Equal(1, exitCode);
        Assert.Equal($"Error: bad argument{Environment.NewLine}", stdErr);
    }

    /// <summary>
    ///     Test that Execute reports an unexpected exception and then re-throws it.
    /// </summary>
    [Fact]
    public void Program_Execute_UnexpectedException_ReportsAndRethrows()
    {
        // Arrange: a command that throws an exception that is not an expected failure
        var registry = new CommandRegistry();
        registry.Register(new TestCommand("defect", (_, _) => throw new NotSupportedException("defect")));

        // Act: execute the command, expecting the exception to escape
        var (exception, _, stdErr) = ToolHost.InvokeExpectingThrow<NotSupportedException>(registry, "defect");

        // Assert: the same exception escaped and the message was reported first
        Assert.Equal("defect", exception.Message);
        Assert.Equal($"Unexpected error: defect{Environment.NewLine}", stdErr);
    }

    /// <summary>
    ///     Test that Execute writes the JSON failure document to standard output when --json is on the command line.
    /// </summary>
    [Fact]
    public void Program_Execute_JsonToolException_WritesErrorDocumentToStdOut()
    {
        // Arrange: a command that throws a ToolException with a hint
        var registry = new CommandRegistry();
        registry.Register(new TestCommand(
            "fail",
            (_, _) => throw new ToolException(ErrorCodes.OutputExists, "Output 'a.png' exists.", "Remove --no-clobber.")));

        // Act: execute the command with --json
        var (exitCode, stdOut, stdErr) = ToolHost.Invoke(registry, "fail", "--json");

        // Assert: exit code 1; the document on standard output has no exit code field; the text report is still on standard error
        Assert.Equal(1, exitCode);
        Assert.Equal(
            "{\"schemaVersion\":2,\"ok\":false,\"command\":\"fail\","
            + "\"error\":{\"code\":\"output-exists\",\"message\":\"Output 'a.png' exists.\",\"hint\":\"Remove --no-clobber.\"}}"
            + Environment.NewLine,
            stdOut);
        Assert.Contains("Error: output-exists: Output 'a.png' exists.", stdErr);
    }

    /// <summary>
    ///     Test that a threshold failure carrying result fields is written as a failure document with those fields, and
    ///     that the exit code is still 1.
    /// </summary>
    [Fact]
    public void Program_Execute_ThresholdFailedWithJson_WritesFailureDocumentWithResultFieldsAndReturnsOne()
    {
        // Arrange: a command that throws threshold-failed with the fields of its result
        var registry = new CommandRegistry();
        registry.Register(new TestCommand(
            "check",
            (_, _) => throw new ToolException(ErrorCodes.ThresholdFailed, "rmse 3 is above the limit 1", "Raise the limit.")
            {
                ResultFields = writer => writer.WriteNumber("rmse", 3)
            }));

        // Act: execute the command with --json
        var (exitCode, stdOut, stdErr) = ToolHost.Invoke(registry, "check", "--json");

        // Assert: exit code 1; one document with ok:false, the error, and the result field; the text report is on standard error
        Assert.Equal(1, exitCode);
        Assert.Equal(
            "{\"schemaVersion\":2,\"ok\":false,\"command\":\"check\","
            + "\"error\":{\"code\":\"threshold-failed\",\"message\":\"rmse 3 is above the limit 1\",\"hint\":\"Raise the limit.\"},"
            + "\"rmse\":3}"
            + Environment.NewLine,
            stdOut);
        Assert.Contains("Error: threshold-failed: rmse 3 is above the limit 1", stdErr);
    }

    /// <summary>
    ///     Test that Execute reports a failure that happened before a command was selected, with a null command.
    /// </summary>
    [Fact]
    public void Program_Execute_JsonBadGlobalOption_WritesErrorDocumentWithNullCommand()
    {
        // Arrange: an empty registry and an unknown option before any command
        var registry = new CommandRegistry();

        // Act: execute with --json and the unknown option
        var (exitCode, stdOut, stdErr) = ToolHost.Invoke(registry, "--json", "--bogus");

        // Assert: exit code 1 and a usage-error document without a command
        Assert.Equal(1, exitCode);
        Assert.Equal(
            "{\"schemaVersion\":2,\"ok\":false,\"command\":null,"
            + "\"error\":{\"code\":\"usage-error\",\"message\":\"Unsupported argument '--bogus'\"}}"
            + Environment.NewLine,
            stdOut);
        Assert.Contains("Error: Unsupported argument '--bogus'", stdErr);
    }

    /// <summary>
    ///     Test that a plain expected exception is reported as operation-failed with the command that was running.
    /// </summary>
    [Fact]
    public void Program_Execute_JsonInvalidOperationException_ReportsOperationFailedForCommand()
    {
        // Arrange: a command that throws a plain InvalidOperationException
        var registry = new CommandRegistry();
        registry.Register(new TestCommand("fail", (_, _) => throw new InvalidOperationException("bad state")));

        // Act: execute the command with --json
        var (exitCode, stdOut, _) = ToolHost.Invoke(registry, "--json", "fail");

        // Assert: operation-failed, naming the command taken from the command line
        Assert.Equal(1, exitCode);
        Assert.Equal(
            "{\"schemaVersion\":2,\"ok\":false,\"command\":\"fail\","
            + "\"error\":{\"code\":\"operation-failed\",\"message\":\"bad state\"}}"
            + Environment.NewLine,
            stdOut);
    }

    /// <summary>
    ///     Test that --silent does not suppress the JSON failure document (data) but does suppress the text report, and
    ///     that without --json no document is written.
    /// </summary>
    [Fact]
    public void Program_Execute_JsonSilentOrAbsent_WritesErrorDocumentOnlyWithJson()
    {
        // Arrange: a command that fails with an expected error
        var registry = new CommandRegistry();
        registry.Register(new TestCommand("fail", (_, _) => throw new ToolException(ErrorCodes.OperationFailed, "It failed.")));

        // Act: execute with --json and --silent, with --silent only, and without either
        var (silentExit, silentOut, silentErr) = ToolHost.Invoke(registry, "fail", "--json", "--silent");
        var (quietExit, quietOut, quietErr) = ToolHost.Invoke(registry, "fail", "--silent");
        var (plainExit, plainOut, plainErr) = ToolHost.Invoke(registry, "fail");

        // Assert: exit code 1 each time; --silent --json writes the document and no text report; --silent alone writes
        // nothing; without --json only the text report
        Assert.Equal(1, silentExit);
        Assert.Equal(
            "{\"schemaVersion\":2,\"ok\":false,\"command\":\"fail\","
            + "\"error\":{\"code\":\"operation-failed\",\"message\":\"It failed.\"}}"
            + Environment.NewLine,
            silentOut);
        Assert.Equal(string.Empty, silentErr);
        Assert.Equal(1, quietExit);
        Assert.Equal(string.Empty, quietOut);
        Assert.Equal(string.Empty, quietErr);
        Assert.Equal(1, plainExit);
        Assert.Equal(string.Empty, plainOut);
        Assert.Contains("Error: operation-failed: It failed.", plainErr);
    }

    /// <summary>
    ///     Test that --silent suppresses an expected error of any kind (a ToolException with a hint, an
    ///     InvalidOperationException, and an ArgumentException) but still exits with 1.
    /// </summary>
    [Fact]
    public void Program_Execute_SilentExpectedError_SuppressesConsoleOutput()
    {
        // Arrange: commands that fail in each of the expected ways
        var registry = new CommandRegistry();
        registry.Register(new TestCommand("tool", (_, _) => throw new ToolException(ErrorCodes.OutputExists, "Exists.", "A hint.")));
        registry.Register(new TestCommand("operation", (_, _) => throw new InvalidOperationException("bad state")));
        registry.Register(new TestCommand("argument", (_, _) => throw new ArgumentException("bad argument")));

        // Act: execute each with --silent (before and after the command name)
        var results = new[]
        {
            ToolHost.Invoke(registry, "tool", "--silent"),
            ToolHost.Invoke(registry, "--silent", "operation"),
            ToolHost.Invoke(registry, "argument", "--silent")
        };

        // Assert: exit code 1 and nothing at all on either stream
        foreach (var (exitCode, stdOut, stdErr) in results)
        {
            Assert.Equal(1, exitCode);
            Assert.Equal(string.Empty, stdOut);
            Assert.Equal(string.Empty, stdErr);
        }
    }

    /// <summary>
    ///     Test that --log captures an expected error exactly as it is written to standard error, including the hint.
    /// </summary>
    [Fact]
    public void Program_Execute_LogExpectedError_CapturesReport()
    {
        // Arrange: a failing command and a log file
        using var directory = new TempDirectory();
        var log = directory.Combine("tool.log");
        var registry = new CommandRegistry();
        registry.Register(new TestCommand(
            "fail",
            (_, _) => throw new ToolException(ErrorCodes.OutputExists, "Output 'a.png' exists.", "Remove --no-clobber.")));

        // Act: execute with --log
        var (exitCode, _, stdErr) = ToolHost.Invoke(registry, "fail", "--log", log);

        // Assert: the log holds the same report as standard error, and the file is closed (readable) afterwards
        var expected = $"Error: output-exists: Output 'a.png' exists.{Environment.NewLine}Hint: Remove --no-clobber.{Environment.NewLine}";
        Assert.Equal(1, exitCode);
        Assert.Equal(expected, stdErr);
        Assert.Equal(expected, File.ReadAllText(log));
    }

    /// <summary>
    ///     Test that --silent with --log keeps the error out of the console but in the log, together with the JSON
    ///     failure document when --json is given.
    /// </summary>
    [Fact]
    public void Program_Execute_SilentLogJsonExpectedError_WritesDocumentAndLog()
    {
        // Arrange: a failing command and a log file
        using var directory = new TempDirectory();
        var log = directory.Combine("tool.log");
        var registry = new CommandRegistry();
        registry.Register(new TestCommand("fail", (_, _) => throw new ToolException(ErrorCodes.OperationFailed, "It failed.")));

        // Act: execute with --silent, --log and --json
        var (exitCode, stdOut, stdErr) = ToolHost.Invoke(registry, "fail", "--silent", "--json", "--log", log);

        // Assert: the console carries only the JSON document (data); the log has the text report and the JSON document
        Assert.Equal(1, exitCode);
        Assert.Equal(
            "{\"schemaVersion\":2,\"ok\":false,\"command\":\"fail\","
            + "\"error\":{\"code\":\"operation-failed\",\"message\":\"It failed.\"}}"
            + Environment.NewLine,
            stdOut);
        Assert.Equal(string.Empty, stdErr);
        Assert.Equal(
            $"Error: operation-failed: It failed.{Environment.NewLine}"
            + "{\"schemaVersion\":2,\"ok\":false,\"command\":\"fail\","
            + "\"error\":{\"code\":\"operation-failed\",\"message\":\"It failed.\"}}"
            + Environment.NewLine,
            File.ReadAllText(log));
    }

    /// <summary>
    ///     Test that an unexpected exception is captured in the log before it is re-thrown.
    /// </summary>
    [Fact]
    public void Program_Execute_LogUnexpectedException_CapturesReportAndRethrows()
    {
        // Arrange: a command with a defect and a log file
        using var directory = new TempDirectory();
        var log = directory.Combine("tool.log");
        var registry = new CommandRegistry();
        registry.Register(new TestCommand("defect", (_, _) => throw new NotSupportedException("defect")));

        // Act: execute with --log, expecting the exception to escape
        var (exception, _, stdErr) = ToolHost.InvokeExpectingThrow<NotSupportedException>(registry, "defect", "--log", log);

        // Assert: re-thrown; reported on standard error and in the (closed) log
        Assert.Equal("defect", exception.Message);
        Assert.Equal($"Unexpected error: defect{Environment.NewLine}", stdErr);
        Assert.Equal($"Unexpected error: defect{Environment.NewLine}", File.ReadAllText(log));
    }

    /// <summary>
    ///     Test that a log file that cannot be opened is reported on the console, because no context exists to carry
    ///     the report, even with --silent.
    /// </summary>
    [Fact]
    public void Program_Execute_LogCannotBeOpened_ReportsOnConsole()
    {
        // Arrange: a log path whose folder is an existing file, so neither the folder nor the file can be created
        using var directory = new TempDirectory();
        var blocker = directory.Combine("blocker");
        File.WriteAllText(blocker, "a file, not a folder");
        var log = Path.Join(blocker, "tool.log");
        var registry = new CommandRegistry();
        registry.Register(new TestCommand("ok"));

        // Act: execute with --log
        var (exitCode, stdOut, stdErr) = ToolHost.Invoke(registry, "ok", "--log", log);

        // Assert: exit code 1 and the failure on standard error; the command did not run
        Assert.Equal(1, exitCode);
        Assert.Equal(string.Empty, stdOut);
        Assert.StartsWith("Error: Failed to open log file", stdErr, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Test that a log file in a folder that does not exist is written after the folder is created.
    /// </summary>
    [Fact]
    public void Program_Execute_LogInMissingFolder_CreatesFolderAndLogs()
    {
        // Arrange: a log path in a folder that does not exist, and a command that writes a line
        using var directory = new TempDirectory();
        var log = directory.Combine("missing", "tool.log");
        var registry = new CommandRegistry();
        registry.Register(new TestCommand("say", (context, _) => context.WriteLine("hello")));

        // Act: execute with --log
        var (exitCode, _, stdErr) = ToolHost.Invoke(registry, "say", "--log", log);

        // Assert: success, and the folder and the log file were created
        Assert.Equal(0, exitCode);
        Assert.Equal(string.Empty, stdErr);
        Assert.Contains("hello", File.ReadAllText(log));
    }

    /// <summary>
    ///     Test that an option that takes a value, followed by another global option of the tool, is reported as a
    ///     missing value instead of creating a file named after the option.
    /// </summary>
    [Fact]
    public void Program_Execute_LogFollowedByGlobalOption_ReportsMissingValue()
    {
        // Arrange: a command that would run if the command line were accepted
        var registry = new CommandRegistry();
        var command = new TestCommand("ok");
        registry.Register(command);

        // Act: --log is followed by --silent instead of a file name
        var (exitCode, stdOut, stdErr) = ToolHost.Invoke(registry, "ok", "--log", "--silent");

        // Assert: exit code 1, the plain argument message (no parameter name), and the command did not run
        Assert.Equal(1, exitCode);
        Assert.Equal(string.Empty, stdOut);
        Assert.Equal($"Error: --log requires a filename argument{Environment.NewLine}", stdErr);
        Assert.Null(command.ReceivedArguments);
    }

    /// <summary>
    ///     Test that a file or data failure that reaches Execute is reported as one Error line with exit code 1, not as a
    ///     crash.
    /// </summary>
    /// <param name="kind">The failure to throw from the command.</param>
    [Theory]
    [InlineData("io")]
    [InlineData("file-not-found")]
    [InlineData("unauthorized")]
    [InlineData("file-reference")]
    [InlineData("format")]
    [InlineData("invalid-data")]
    [InlineData("json")]
    public void Program_Execute_FileOrDataFailure_ReportsErrorAndReturnsOne(string kind)
    {
        // Arrange: a command that fails with the given file or data exception
        var failure = CreateFailure(kind);
        var registry = new CommandRegistry();
        registry.Register(new TestCommand("fail", (_, _) => throw failure));

        // Act: execute the command
        var (exitCode, stdOut, stdErr) = ToolHost.Invoke(registry, "fail");

        // Assert: exit code 1 and a single Error line with the message, without a stack trace
        Assert.Equal(1, exitCode);
        Assert.Equal(string.Empty, stdOut);
        Assert.Equal($"Error: {failure.Message}{Environment.NewLine}", stdErr);
    }

    /// <summary>
    ///     Test that IsExpectedError classifies argument, operation, file, and data failures as expected.
    /// </summary>
    /// <param name="kind">The failure to classify.</param>
    [Theory]
    [InlineData("argument")]
    [InlineData("operation")]
    [InlineData("io")]
    [InlineData("file-not-found")]
    [InlineData("unauthorized")]
    [InlineData("file-reference")]
    [InlineData("format")]
    [InlineData("invalid-data")]
    [InlineData("json")]
    public void Program_IsExpectedError_UserCorrectableFailure_ReturnsTrue(string kind)
    {
        // Arrange / Act / Assert: the failure is expected
        Assert.True(Program.IsExpectedError(CreateFailure(kind)));
    }

    /// <summary>
    ///     Test that IsExpectedError leaves defects to the unexpected-error path.
    /// </summary>
    [Fact]
    public void Program_IsExpectedError_Defect_ReturnsFalse()
    {
        // Arrange / Act / Assert: defects are not expected failures
        Assert.False(Program.IsExpectedError(new NotSupportedException("defect")));
        Assert.False(Program.IsExpectedError(new NullReferenceException("defect")));
        Assert.False(Program.IsExpectedError(new KeyNotFoundException("defect")));
    }

    /// <summary>
    ///     Creates a failure of the given kind, for the expected-error tests.
    /// </summary>
    /// <param name="kind">The kind of failure.</param>
    /// <returns>The exception.</returns>
    private static Exception CreateFailure(string kind) => kind switch
    {
        "argument" => new ArgumentException("bad argument"),
        "operation" => new InvalidOperationException("bad operation"),
        "io" => new IOException("the disk is full"),
        "file-not-found" => new FileNotFoundException("the file is gone"),
        "unauthorized" => new UnauthorizedAccessException("access is denied"),
        "file-reference" => new DemaConsulting.CanvasNet.Files.FileReferenceException(
            DemaConsulting.CanvasNet.Files.FileReferenceFailureKind.NetworkPath, "//server/share/x.png"),
        "format" => new FormatException("the number is malformed"),
        "invalid-data" => new InvalidDataException("the data is corrupt"),
        "json" => new System.Text.Json.JsonException("the JSON is malformed"),
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown failure kind.")
    };

    /// <summary>
    ///     Test that an unexpected exception produces no JSON document, even with --json.
    /// </summary>
    [Fact]
    public void Program_Execute_JsonUnexpectedException_WritesNoDocumentAndRethrows()
    {
        // Arrange: a command with a defect
        var registry = new CommandRegistry();
        registry.Register(new TestCommand("defect", (_, _) => throw new NotSupportedException("defect")));

        // Act: execute with --json, expecting the exception to escape
        var (exception, stdOut, stdErr) = ToolHost.InvokeExpectingThrow<NotSupportedException>(registry, "defect", "--json");

        // Assert: re-thrown, reported on standard error, and nothing on standard output
        Assert.Equal("defect", exception.Message);
        Assert.Equal(string.Empty, stdOut);
        Assert.Contains("Unexpected error: defect", stdErr);
    }
}
