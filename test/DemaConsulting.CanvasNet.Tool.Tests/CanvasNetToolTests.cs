using System.Text.Json;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.Tool.Commands;

namespace DemaConsulting.CanvasNet.Tool.Tests;

/// <summary>
///     System-level tests of the CanvasNet Tool. Most tests run the tool as a real process via
///     <c>dotnet</c>; the error-policy tests run it in-process with an injected command so that
///     standard output and standard error can be examined separately.
/// </summary>
[Collection("Sequential")]
public partial class CanvasNetToolTests
{
    /// <summary>
    ///     The path of the tool assembly in the test output directory.
    /// </summary>
    private readonly string _dllPath;

    /// <summary>
    ///     Initialize test by locating the CanvasNet Tool DLL.
    /// </summary>
    public CanvasNetToolTests()
    {
        // The DLL should be in the same directory as the test assembly
        // because the test project references the tool project
        var baseDir = AppContext.BaseDirectory;
        _dllPath = PathHelpers.SafePathCombine(baseDir, "DemaConsulting.CanvasNet.Tool.dll");

        Assert.True(File.Exists(_dllPath), $"Could not find CanvasNet Tool DLL at {_dllPath}");
    }

    /// <summary>
    ///     Test that version flag outputs version information.
    /// </summary>
    [Fact]
    [Trait("Category", "Platform")]
    public void CanvasNetTool_VersionFlag_Provided_OutputsVersion()
    {
        // Arrange: (none - constructor initializes _dllPath)

        // Act: run the tool with version flag
        var exitCode = Runner.Run(out var output, "dotnet", _dllPath, "--version");

        // Assert: version string is printed; no banner or errors
        Assert.Equal(0, exitCode);
        Assert.Matches(@"\d+\.\d+\.\d+", output);
        Assert.DoesNotContain("Error", output);
        Assert.DoesNotContain("Copyright", output);
    }

    /// <summary>
    ///     Test that help flag outputs usage information.
    /// </summary>
    [Fact]
    [Trait("Category", "Platform")]
    public void CanvasNetTool_HelpFlag_Provided_OutputsUsageInformation()
    {
        // Arrange: (none - constructor initializes _dllPath)

        // Act: run the tool with help flag
        var exitCode = Runner.Run(out var output, "dotnet", _dllPath, "--help");

        // Assert: usage text contains required sections and key flags
        Assert.Equal(0, exitCode);
        Assert.Contains("Usage:", output);
        Assert.Contains("Options:", output);
        Assert.Contains("--version", output);
        Assert.Contains("--help", output);
    }

    /// <summary>
    ///     Test that no arguments displays the tool banner and a usage hint.
    /// </summary>
    [Fact]
    public void CanvasNetTool_NoArguments_Invoked_DisplaysBanner()
    {
        // Arrange: (none - constructor initializes _dllPath)

        // Act: run the tool with no arguments
        var exitCode = Runner.Run(out var output, "dotnet", _dllPath);

        // Assert: banner is displayed with tool name and copyright, followed by the usage hint; exit code is success
        Assert.Equal(0, exitCode);
        Assert.Contains("CanvasNet Tool version", output);
        Assert.Contains("Copyright", output);
        Assert.Contains("Usage: canvasnet", output);
    }

    /// <summary>
    ///     Test that validate flag runs self-validation and outputs summary.
    /// </summary>
    [Fact]
    public void CanvasNetTool_ValidateFlag_Provided_RunsValidation()
    {
        // Arrange: (none - constructor initializes _dllPath)

        // Act: run the tool with validate flag
        var exitCode = Runner.Run(out var output, "dotnet", _dllPath, "--validate");

        // Assert: validation summary is present; exit code is success
        Assert.Equal(0, exitCode);
        Assert.Contains("Total Tests:", output);
        Assert.Contains("Passed:", output);
    }

    /// <summary>
    ///     Test that validate with --results flag generates a TRX file.
    /// </summary>
    [Fact]
    public void CanvasNetTool_ValidateWithTrxResults_Requested_GeneratesTrxFile()
    {
        // Arrange: temporary TRX results file path
        var resultsFile = Path.Join(Path.GetTempPath(), $"canvasnet_system_test_{Guid.NewGuid()}.trx");

        try
        {
            // Act: run validation with TRX results output
            var exitCode = Runner.Run(out _, "dotnet", _dllPath, "--validate", "--results", resultsFile);

            // Assert: results file is created with valid TRX structure
            Assert.Equal(0, exitCode);
            Assert.True(File.Exists(resultsFile), "Results file was not created");

            var trxContent = File.ReadAllText(resultsFile);
            Assert.Contains("<TestRun", trxContent);
            Assert.Contains("</TestRun>", trxContent);
        }
        finally
        {
            if (File.Exists(resultsFile))
            {
                File.Delete(resultsFile);
            }
        }
    }

    /// <summary>
    ///     Test that validate with --result (legacy alias) flag generates a results file.
    /// </summary>
    [Fact]
    public void CanvasNetTool_ResultAlias_LegacyFlag_WritesResultsFile()
    {
        // Arrange: temporary TRX results file path; use legacy --result alias
        var resultsFile = Path.Join(Path.GetTempPath(), $"canvasnet_system_test_{Guid.NewGuid()}.trx");

        try
        {
            // Act: run validation with legacy --result alias
            var exitCode = Runner.Run(out _, "dotnet", _dllPath, "--validate", "--result", resultsFile);

            // Assert: results file is created; exit code is success
            Assert.Equal(0, exitCode);
            Assert.True(File.Exists(resultsFile), "Results file was not created for legacy --result alias");
        }
        finally
        {
            if (File.Exists(resultsFile))
            {
                File.Delete(resultsFile);
            }
        }
    }

    /// <summary>
    ///     Test that validate with an unsupported results extension returns a non-zero exit code.
    /// </summary>
    [Fact]
    public void CanvasNetTool_ValidateWithBadExtension_ExtensionInvalid_ReturnsNonZero()
    {
        // Arrange: unsupported results file extension triggers WriteError -> ExitCode 1
        var resultsFile = Path.Join(Path.GetTempPath(), $"canvasnet_system_test_{Guid.NewGuid()}.bad");

        try
        {
            // Act: run validation with unsupported extension
            var exitCode = Runner.Run(out _, "dotnet", _dllPath, "--validate", "--results", resultsFile);

            // Assert: non-zero exit code indicates the error path was triggered
            Assert.NotEqual(0, exitCode);
            Assert.False(File.Exists(resultsFile), "No file should be created for unsupported extension");
        }
        finally
        {
            if (File.Exists(resultsFile))
            {
                File.Delete(resultsFile);
            }
        }
    }

    /// <summary>
    ///     Test that silent flag suppresses output.
    /// </summary>
    [Fact]
    public void CanvasNetTool_SilentFlag_Provided_SuppressesOutput()
    {
        // Arrange: (none - constructor initializes _dllPath)

        // Act: run the tool with --version and --silent to produce deterministic silent output
        var exitCode = Runner.Run(out var output, "dotnet", _dllPath, "--version", "--silent");

        // Assert: no console output in silent mode
        Assert.Equal(0, exitCode);
        Assert.True(string.IsNullOrWhiteSpace(output), $"Expected no output in silent mode but got: {output}");
    }

    /// <summary>
    ///     Test that log flag writes output to a file.
    /// </summary>
    [Fact]
    public void CanvasNetTool_LogFlag_Provided_WritesOutputToFile()
    {
        // Arrange: temporary log file path
        var logFile = Path.GetTempFileName();

        try
        {
            // Act: run the tool with log flag
            var exitCode = Runner.Run(out var output, "dotnet", _dllPath, "--log", logFile);

            // Assert: log file is created and contains tool output; console output matches
            Assert.Equal(0, exitCode);
            Assert.True(File.Exists(logFile), "Log file was not created");

            var logContent = File.ReadAllText(logFile);
            Assert.Contains("CanvasNet Tool version", logContent);
            Assert.Contains("CanvasNet Tool version", output);
        }
        finally
        {
            if (File.Exists(logFile))
            {
                File.Delete(logFile);
            }
        }
    }

    /// <summary>
    ///     Test that a log file in a folder that does not exist is written after the tool creates the folder.
    /// </summary>
    [Fact]
    public void CanvasNetTool_LogFlag_MissingFolder_CreatesFolderAndWritesLog()
    {
        // Arrange: a log path two missing folder levels below a temporary folder
        using var directory = new TempDirectory();
        var logFile = directory.Combine("logs", "run", "tool.log");

        // Act: run the tool with the log flag
        var exitCode = Runner.Run(out _, "dotnet", _dllPath, "--log", logFile);

        // Assert: success, and the log file was written into the created folders
        Assert.Equal(0, exitCode);
        Assert.Contains("CanvasNet Tool version", File.ReadAllText(logFile));
    }

    /// <summary>
    ///     Test that a log file whose folder cannot be created is reported as an error with exit code 1.
    /// </summary>
    [Fact]
    public void CanvasNetTool_LogFlag_FolderCannotBeCreated_ReportsError()
    {
        // Arrange: a log path whose folder is an existing file
        using var directory = new TempDirectory();
        var blocker = directory.Combine("blocker");
        File.WriteAllText(blocker, "a file, not a folder");

        // Act: run the tool with the log flag
        var exitCode = Runner.Run(out var output, "dotnet", _dllPath, "--log", Path.Join(blocker, "tool.log"));

        // Assert: exit code 1 and one Error line, without a stack trace
        Assert.Equal(1, exitCode);
        Assert.Contains("Error: Failed to open log file", output);
        Assert.DoesNotContain("Error: Error:", output);
        Assert.DoesNotContain("   at ", output);
    }

    /// <summary>
    ///     Test that a log flag followed by another option of the tool is reported as a missing file name.
    /// </summary>
    [Fact]
    public void CanvasNetTool_LogFlag_FollowedByOption_ReportsMissingValue()
    {
        // Arrange: (none - constructor initializes _dllPath)

        // Act: run the tool with --log followed by --silent instead of a file name
        var exitCode = Runner.Run(out var output, "dotnet", _dllPath, "--log", "--silent");

        // Assert: exit code 1 and the plain message, without a parameter name
        Assert.Equal(1, exitCode);
        Assert.Contains("Error: --log requires a filename argument", output);
        Assert.DoesNotContain("(Parameter", output);
    }

    /// <summary>
    ///     Test that validate with --results flag generates a JUnit XML file.
    /// </summary>
    [Fact]
    public void CanvasNetTool_ValidateWithXmlResults_Requested_GeneratesJUnitFile()
    {
        // Arrange: temporary XML results file path
        var resultsFile = Path.Join(Path.GetTempPath(), $"canvasnet_system_test_{Guid.NewGuid()}.xml");

        try
        {
            // Act: run validation with JUnit XML results output
            var exitCode = Runner.Run(out _, "dotnet", _dllPath, "--validate", "--results", resultsFile);

            // Assert: results file is created with valid JUnit structure
            Assert.Equal(0, exitCode);
            Assert.True(File.Exists(resultsFile), "Results file was not created");

            var xmlContent = File.ReadAllText(resultsFile);
            Assert.Contains("<testsuites", xmlContent);
        }
        finally
        {
            if (File.Exists(resultsFile))
            {
                File.Delete(resultsFile);
            }
        }
    }

    /// <summary>
    ///     Test that an unknown argument causes an error message and non-zero exit code.
    /// </summary>
    [Fact]
    public void CanvasNetTool_UnknownArgument_Provided_ReturnsError()
    {
        // Arrange: (none - constructor initializes _dllPath)

        // Act: run the tool with an unknown argument
        var exitCode = Runner.Run(out var output, "dotnet", _dllPath, "--unknown");

        // Assert: non-zero exit code and error message naming the unrecognized flag
        Assert.NotEqual(0, exitCode);
        Assert.Contains("Error", output);
        Assert.Contains("--unknown", output);
    }

    /// <summary>
    ///     Test that an unknown command is reported as a concise usage error.
    /// </summary>
    [Fact]
    public void CanvasNetTool_UnknownCommand_Provided_ReturnsConciseUsageError()
    {
        // Arrange: (none - constructor initializes _dllPath)

        // Act: run the tool with a command that does not exist
        var exitCode = Runner.Run(out var output, "dotnet", _dllPath, "bogus");

        // Assert: exit code 1, a one-line error naming the code and the command, and no stack trace
        Assert.Equal(1, exitCode);
        Assert.Contains("Error: usage-error: Unknown command 'bogus'", output);
        Assert.DoesNotContain("   at ", output);
        Assert.DoesNotContain("Exception", output);
    }

    /// <summary>
    ///     Test that validate with depth flag outputs headings at the specified depth.
    /// </summary>
    [Fact]
    public void CanvasNetTool_ValidateWithDepth_DepthThree_OutputsCorrectHeadingLevel()
    {
        // Arrange: (none - constructor initializes _dllPath)

        // Act: run validation with heading depth 3
        var exitCode = Runner.Run(out var output, "dotnet", _dllPath, "--validate", "--depth", "3");

        // Assert: output contains level-3 markdown headings
        Assert.Equal(0, exitCode);
        Assert.Contains("### DEMA Consulting CanvasNet Tool", output);
    }

    /// <summary>
    ///     Test that a command's output is exactly what the command writes, with no banner.
    /// </summary>
    [Fact]
    public void CanvasNetTool_CommandOutput_CommandRuns_HasNoBanner()
    {
        // Arrange: a registry with one command that writes a single line
        var registry = new CommandRegistry();
        registry.Register(new TestCommand("greet", (context, _) => context.WriteLine("hello")));

        // Act: run the command in-process
        var (exitCode, stdOut, stdErr) = ToolHost.Invoke(registry, "greet");

        // Assert: standard output is exactly the command's line; nothing on standard error
        Assert.Equal(0, exitCode);
        Assert.Equal("hello" + Environment.NewLine, stdOut);
        Assert.Equal(string.Empty, stdErr);
    }

    /// <summary>
    ///     Test that a command is selected by the first non-option argument wherever the global options appear.
    /// </summary>
    [Fact]
    public void CanvasNetTool_CommandDispatch_GlobalFlagsAnywhere_RunsCommandWithItsArguments()
    {
        // Arrange: a registry with a command that records what it receives
        var command = new TestCommand("greet");
        var registry = new CommandRegistry();
        registry.Register(command);

        // Act: global --silent before the command, command arguments (including an unknown option) after it
        var (exitCode, stdOut, _) = ToolHost.Invoke(registry, "--silent", "greet", "input.png", "--width", "10");

        // Assert: the command ran with its own arguments only, and the global flag was honored
        Assert.Equal(0, exitCode);
        Assert.Equal(["input.png", "--width", "10"], command.ReceivedArguments);
        Assert.Equal(string.Empty, stdOut);
    }

    /// <summary>
    ///     Test that an expected command failure is reported concisely on standard error with exit code 1.
    /// </summary>
    [Fact]
    public void CanvasNetTool_ExpectedFailure_CommandThrowsToolException_ReportsConciseError()
    {
        // Arrange: a command that fails with an expected, user-correctable error
        var registry = new CommandRegistry();
        registry.Register(new TestCommand(
            "fail",
            (_, _) => throw new ToolException(ErrorCodes.InputNotFound, "File 'x.png' was not found.", "Check the path.")));

        // Act: run the failing command
        var (exitCode, stdOut, stdErr) = ToolHost.Invoke(registry, "fail");

        // Assert: exit code 1, the code, message and hint on standard error, nothing on standard output, no stack trace
        Assert.Equal(1, exitCode);
        Assert.Equal(string.Empty, stdOut);
        Assert.Contains("Error: input-not-found: File 'x.png' was not found.", stdErr);
        Assert.Contains("Hint: Check the path.", stdErr);
        Assert.DoesNotContain("   at ", stdErr);
    }

    /// <summary>
    ///     Test that an unexpected exception is reported and re-thrown rather than converted to an exit code.
    /// </summary>
    [Fact]
    public void CanvasNetTool_UnexpectedError_CommandThrowsUnexpectedException_IsReThrown()
    {
        // Arrange: a command with a defect (an exception type that is not an expected failure)
        var registry = new CommandRegistry();
        registry.Register(new TestCommand("defect", (_, _) => throw new NotSupportedException("boom")));

        // Act: run the defective command, expecting the exception to escape the entry point
        var (exception, _, stdErr) = ToolHost.InvokeExpectingThrow<NotSupportedException>(registry, "defect");

        // Assert: the original exception escaped and was also reported on standard error
        Assert.Equal("boom", exception.Message);
        Assert.Contains("Unexpected error: boom", stdErr);
    }

    /// <summary>
    ///     Test that the formats command lists the formats as text, with no banner.
    /// </summary>
    [Fact]
    public void CanvasNetTool_Formats_Requested_ListsFormats()
    {
        // Arrange: (none - constructor initializes _dllPath)

        // Act: run the formats command
        var exitCode = Runner.Run(out var output, "dotnet", _dllPath, "formats");

        // Assert: the listing starts the output and names the formats and limits; no banner
        Assert.Equal(0, exitCode);
        Assert.StartsWith("Input formats:", output);
        Assert.Contains("png", output);
        Assert.Contains("pdf", output);
        Assert.Contains("Output formats:", output);
        Assert.Contains("Maximum image dimension: 8192 pixels", output);
        Assert.DoesNotContain("Copyright", output);
    }

    /// <summary>
    ///     Test that the formats command writes exactly one JSON document with the schema version when --json is given.
    /// </summary>
    [Fact]
    public void CanvasNetTool_Formats_JsonRequested_WritesJsonDocument()
    {
        // Arrange: (none - constructor initializes _dllPath)

        // Act: run the formats command with --json
        var exitCode = Runner.Run(out var output, "dotnet", _dllPath, "formats", "--json");

        // Assert: the whole output is one parsable single-line document describing the formats
        Assert.Equal(0, exitCode);
        Assert.Single(output.Split('\n', StringSplitOptions.RemoveEmptyEntries));
        using var document = JsonDocument.Parse(output);
        var root = document.RootElement;
        Assert.Equal(2, root.GetProperty("schemaVersion").GetInt32());
        Assert.True(root.GetProperty("ok").GetBoolean());
        Assert.Equal("formats", root.GetProperty("command").GetString());
        Assert.Contains(root.GetProperty("inputs").EnumerateArray(), f => f.GetProperty("format").GetString() == "pdf");
        Assert.Contains(root.GetProperty("outputs").EnumerateArray(), f => f.GetProperty("format").GetString() == "png");
        Assert.Equal(8192, root.GetProperty("maxDimension").GetInt32());
    }

    /// <summary>
    ///     Test that an expected failure with --json is also written to standard output as an error document.
    /// </summary>
    [Fact]
    public void CanvasNetTool_Json_ExpectedFailure_WritesErrorDocumentAndStderrMessage()
    {
        // Arrange: a command that fails with an expected error
        var registry = new CommandRegistry();
        registry.Register(new TestCommand(
            "fail",
            (_, _) => throw new ToolException(ErrorCodes.InputNotFound, "File 'x.png' was not found.", "Check the path.")));

        // Act: run the failing command with --json
        var (exitCode, stdOut, stdErr) = ToolHost.Invoke(registry, "fail", "--json");

        // Assert: exit code 1; standard output is the error document; standard error still has the message
        Assert.Equal(1, exitCode);
        using var document = JsonDocument.Parse(stdOut);
        var root = document.RootElement;
        Assert.Equal(2, root.GetProperty("schemaVersion").GetInt32());
        Assert.False(root.GetProperty("ok").GetBoolean());
        Assert.Equal("fail", root.GetProperty("command").GetString());
        Assert.Equal("input-not-found", root.GetProperty("error").GetProperty("code").GetString());
        Assert.Equal("File 'x.png' was not found.", root.GetProperty("error").GetProperty("message").GetString());
        Assert.Equal("Check the path.", root.GetProperty("error").GetProperty("hint").GetString());
        Assert.False(root.TryGetProperty("exitCode", out _));
        Assert.Contains("Error: input-not-found: File 'x.png' was not found.", stdErr);
    }

    /// <summary>
    ///     Test that a bad global option with --json is reported as an error document, before any command is known.
    /// </summary>
    [Fact]
    public void CanvasNetTool_Json_BadGlobalOption_WritesErrorDocument()
    {
        // Arrange: (none)

        // Act: run the tool with --json and an unknown option before any command
        var (exitCode, stdOut, stdErr) = ToolHost.Invoke("--json", "--bogus");

        // Assert: exit code 1; a usage-error document with a null command; the text report on standard error
        Assert.Equal(1, exitCode);
        using var document = JsonDocument.Parse(stdOut);
        var root = document.RootElement;
        Assert.False(root.GetProperty("ok").GetBoolean());
        Assert.Equal(JsonValueKind.Null, root.GetProperty("command").ValueKind);
        Assert.Equal("usage-error", root.GetProperty("error").GetProperty("code").GetString());
        Assert.Contains("Error: Unsupported argument '--bogus'", stdErr);
    }

    /// <summary>
    ///     Test that --silent does not suppress the error document: it is data, not chatter.
    /// </summary>
    [Fact]
    public void CanvasNetTool_Json_SilentFlag_StillWritesErrorDocument()
    {
        // Arrange: (none)

        // Act: run a failing invocation with both --json and --silent
        var (exitCode, stdOut, stdErr) = ToolHost.Invoke("formats", "extra", "--json", "--silent");

        // Assert: exit code 1; standard output is the stable-code error document; the text report stays suppressed
        Assert.Equal(1, exitCode);
        using var document = JsonDocument.Parse(stdOut);
        var root = document.RootElement;
        Assert.False(root.GetProperty("ok").GetBoolean());
        Assert.Equal("formats", root.GetProperty("command").GetString());
        Assert.Equal("usage-error", root.GetProperty("error").GetProperty("code").GetString());
        Assert.Equal(string.Empty, stdErr);
    }

    /// <summary>
    ///     Test that --silent does not suppress the result document of a successful command.
    /// </summary>
    [Fact]
    public void CanvasNetTool_Json_SilentFlag_StillWritesResultDocument()
    {
        // Arrange: (none)

        // Act: run a succeeding command with both --json and --silent
        var (exitCode, stdOut, stdErr) = ToolHost.Invoke("formats", "--json", "--silent");

        // Assert: exit code 0; standard output is the result document; nothing on standard error
        Assert.Equal(0, exitCode);
        using var document = JsonDocument.Parse(stdOut);
        Assert.True(document.RootElement.GetProperty("ok").GetBoolean());
        Assert.Equal("formats", document.RootElement.GetProperty("command").GetString());
        Assert.Equal(string.Empty, stdErr);
    }

    /// <summary>
    ///     Test that --silent without --json writes nothing human-readable, for a success and for a failure.
    /// </summary>
    [Fact]
    public void CanvasNetTool_SilentWithoutJson_WritesNothing()
    {
        // Arrange: (none)

        // Act: run a succeeding and a failing invocation with --silent only
        var success = ToolHost.Invoke("formats", "--silent");
        var failure = ToolHost.Invoke("formats", "extra", "--silent");

        // Assert: exit codes are unchanged and both streams are empty both times
        Assert.Equal(0, success.ExitCode);
        Assert.Equal(string.Empty, success.StdOut);
        Assert.Equal(string.Empty, success.StdErr);
        Assert.Equal(1, failure.ExitCode);
        Assert.Equal(string.Empty, failure.StdOut);
        Assert.Equal(string.Empty, failure.StdErr);
    }

    /// <summary>
    ///     Test that --silent does not suppress the help of a command as JSON (data) but suppresses it as text.
    /// </summary>
    [Fact]
    public void CanvasNetTool_Json_SilentFlag_HelpIsWrittenOnlyAsJson()
    {
        // Arrange: (none)

        // Act: ask for the help of a command with --silent, as JSON (global and --format) and as text
        var global = ToolHost.Invoke("help", "formats", "--json", "--silent");
        var format = ToolHost.Invoke("help", "formats", "--format", "json", "--silent");
        var text = ToolHost.Invoke("help", "formats", "--silent");

        // Assert: both JSON forms write one document; the text form writes nothing
        Assert.Equal(0, global.ExitCode);
        using var globalDocument = JsonDocument.Parse(global.StdOut);
        Assert.True(globalDocument.RootElement.GetProperty("ok").GetBoolean());
        Assert.Equal(0, format.ExitCode);
        using var formatDocument = JsonDocument.Parse(format.StdOut);
        Assert.True(formatDocument.RootElement.GetProperty("ok").GetBoolean());
        Assert.Equal(0, text.ExitCode);
        Assert.Equal(string.Empty, text.StdOut);
        Assert.Equal(string.Empty, text.StdErr);
    }

    /// <summary>
    ///     Test that a command reads the option forms through the argument reader, in command-line order.
    /// </summary>
    [Fact]
    public void CanvasNetTool_CommandLineGrammar_OptionForms_ReadByCommand()
    {
        // Arrange: a command that echoes what the argument reader found
        OptionSpec[] specs =
        [
            new("--output", ["-o"], true, "The output file", "file"),
            new("--crop", [], true, "Crop", "geometry", Repeatable: true),
            new("--resize", [], true, "Resize", "size"),
            new("--no-clobber", [], false, "Do not overwrite"),
            new("-D", [], true, "Define", "name=value", Repeatable: true)
        ];
        var registry = new CommandRegistry();
        registry.Register(new TestCommand("echo", (context, args) =>
        {
            var reader = ArgumentReader.Parse("echo", args, specs);
            context.WriteLine(string.Join(' ', reader.Ordered.Select(o => $"{o.Name}={o.Value}")) + " | " + string.Join(' ', reader.Positionals));
        }));

        // Act: mix the separate, equals, short, and attached forms, a repeated option, and positional arguments
        var (exitCode, stdOut, _) = ToolHost.Invoke(
            registry,
            "echo", "in.png", "-o=a.png", "--crop", "1,2,3,4", "-Dx=1", "--resize=10x10", "--crop=5,6,7,8", "--no-clobber", "extra");

        // Assert: the options are in command-line order under their canonical names; the positionals are in order
        Assert.Equal(0, exitCode);
        Assert.Equal(
            $"--output=a.png --crop=1,2,3,4 -D=x=1 --resize=10x10 --crop=5,6,7,8 --no-clobber= | in.png extra{Environment.NewLine}",
            stdOut);
    }

    /// <summary>
    ///     Test that an unknown option of a command is reported as a concise usage error.
    /// </summary>
    [Fact]
    public void CanvasNetTool_CommandLineGrammar_UnknownOption_ReportsUsageError()
    {
        // Arrange: (none - constructor initializes _dllPath)

        // Act: run a command with an option it does not have
        var exitCode = Runner.Run(out var output, "dotnet", _dllPath, "formats", "--bogus");

        // Assert: exit code 1 and a concise usage error naming the option and the command
        Assert.Equal(1, exitCode);
        Assert.Contains("Error: usage-error: Unknown option '--bogus' for 'formats'.", output);
        Assert.DoesNotContain("   at ", output);
    }

    /// <summary>
    ///     Test that the render command renders an SVG drawing to a PNG and reports it in one line.
    /// </summary>
    [Fact]
    public void CanvasNetTool_Render_SvgToPng_WritesImageAndResultLine()
    {
        // Arrange: the SVG fixture and an output path
        using var directory = new TempDirectory();
        var svg = FixtureFactory.FixturePath("shapes.svg");
        var output = directory.Combine("shapes.png");

        // Act: run the render command as a real process, at twice the natural size
        var exitCode = Runner.Run(out var text, "dotnet", _dllPath, "render", svg, "--scale", "2", "-o", output);

        // Assert: success, one line naming the output, and a 200x160 image with the shapes flattened over white
        Assert.Equal(0, exitCode);
        Assert.Equal($"wrote {output} (200x160 png, {new FileInfo(output).Length} bytes) from {svg}", text.TrimEnd());
        using var image = PngCodec.Load(output);
        Assert.Equal((200, 160), (image.Width, image.Height));
        Assert.Equal(new Rgba32(255, 0, 0, 255), image[50, 50]);
        Assert.Equal(new Rgba32(255, 255, 255, 255), image[2, 2]);
    }

    /// <summary>
    ///     Test that the render command draws SVG text even though the tool registers no fonts.
    /// </summary>
    [Fact]
    public void CanvasNetTool_Render_SvgWithText_DrawsTextWithDefaultFont()
    {
        // Arrange: an SVG whose only content is black text in a generic family, and an output path
        using var directory = new TempDirectory();
        var svg = directory.Combine("text.svg");
        File.WriteAllText(
            svg,
            "<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 200 60'>" +
            "<text x='5' y='45' font-size='40' fill='black' font-family='Arial, sans-serif'>Hamburg</text></svg>");
        var output = directory.Combine("text.png");

        // Act: run the render command as a real process
        var exitCode = Runner.Run(out _, "dotnet", _dllPath, "render", svg, "-o", output);

        // Assert: success, and the text left dark pixels on the white background
        Assert.Equal(0, exitCode);
        using var image = PngCodec.Load(output);
        var dark = 0;
        for (var y = 0; y < image.Height; y++)
        {
            for (var x = 0; x < image.Width; x++)
            {
                if (image[x, y].R < 128)
                {
                    dark++;
                }
            }
        }

        Assert.True(dark > 0, "The rendered image has no dark pixels, so the SVG text was not drawn.");
    }

    /// <summary>
    ///     Test that the render command accepts CSS length units - the reported case, a
    ///     <c>font-size="10px"</c> text that used to fail with <c>corrupt-input</c> - and converts a
    ///     unit-bearing root size and shape size to user units (1in is 96).
    /// </summary>
    [Fact]
    public void CanvasNetTool_Render_SvgWithLengthUnits_RendersWithoutCorruptInput()
    {
        // Arrange: a 1in x 1in drawing with a red 0.5in square and px-sized black text over it
        using var directory = new TempDirectory();
        var svg = directory.Combine("units.svg");
        File.WriteAllText(
            svg,
            "<svg xmlns='http://www.w3.org/2000/svg' width='1in' height='1in'>" +
            "<rect x='0' y='0' width='0.5in' height='0.5in' fill='red'/>" +
            "<text x='4' y='30' font-size='10px' fill='black' font-family='sans-serif'>Hamburg</text></svg>");
        var output = directory.Combine("units.png");

        // Act: run the render command as a real process
        var exitCode = Runner.Run(out var text, "dotnet", _dllPath, "render", svg, "-o", output);

        // Assert: success (no corrupt-input), a 96x96 image, the red square 48 wide, and dark text pixels
        Assert.Equal(0, exitCode);
        Assert.DoesNotContain("corrupt-input", text, StringComparison.Ordinal);
        using var image = PngCodec.Load(output);
        Assert.Equal((96, 96), (image.Width, image.Height));
        Assert.Equal(new Rgba32(255, 0, 0, 255), image[40, 40]);
        Assert.Equal(new Rgba32(255, 255, 255, 255), image[60, 60]);
        var dark = 0;
        for (var y = 0; y < 40; y++)
        {
            for (var x = 0; x < image.Width; x++)
            {
                if (image[x, y].R < 100 && image[x, y].G < 100)
                {
                    dark++;
                }
            }
        }

        Assert.True(dark > 0, "The rendered image has no dark pixels, so the 10px SVG text was not drawn.");
    }

    /// <summary>
    ///     Test that the render command writes exactly one JSON document with the documented keys when --json is given.
    /// </summary>
    [Fact]
    public void CanvasNetTool_Render_JsonRequested_WritesJsonDocument()
    {
        // Arrange: a PNG and an output path
        using var directory = new TempDirectory();
        var input = FixtureFactory.WriteSource(directory.Path, "png");
        var output = directory.Combine("out.jpg");

        // Act: run the render command as a real process with --json
        var exitCode = Runner.Run(out var text, "dotnet", _dllPath, "render", input, "-o", output, "--quality", "80", "--json");

        // Assert: the whole output is one document that describes the input and the output
        Assert.Equal(0, exitCode);
        Assert.Single(text.Split('\n', StringSplitOptions.RemoveEmptyEntries));
        using var document = JsonDocument.Parse(text);
        var root = document.RootElement;
        Assert.True(root.GetProperty("ok").GetBoolean());
        Assert.Equal("render", root.GetProperty("command").GetString());
        Assert.Equal("png", root.GetProperty("input").GetProperty("format").GetString());
        var written = root.GetProperty("outputs")[0];
        Assert.Equal("jpeg", written.GetProperty("format").GetString());
        Assert.Equal(new FileInfo(output).Length, written.GetProperty("bytes").GetInt64());
    }

    /// <summary>
    ///     Test that the convert alias writes every output format and each file decodes with the codec of its format.
    /// </summary>
    [Fact]
    public void CanvasNetTool_Convert_EachOutputFormat_WritesDecodableFile()
    {
        // Arrange: a PNG
        using var directory = new TempDirectory();
        var input = FixtureFactory.WriteSource(directory.Path, "png");
        using var expected = FixtureFactory.CreateGradient();

        foreach (var extension in new[] { ".png", ".bmp", ".tif", ".jpg" })
        {
            var output = directory.Combine("converted" + extension);

            // Act: convert it as a real process through the alias
            var exitCode = Runner.Run(out _, "dotnet", _dllPath, "convert", input, "-o", output);

            // Assert: success, and the pixels (exactly, except for JPEG)
            Assert.Equal(0, exitCode);
            using var decoded = SurfaceAssert.Load(output);
            if (extension == ".jpg")
            {
                SurfaceAssert.CloseOnAverage(expected, decoded, 8);
            }
            else
            {
                SurfaceAssert.Equal(expected, decoded);
            }
        }
    }

    /// <summary>
    ///     Test that the info command describes a file as text and as JSON.
    /// </summary>
    [Fact]
    public void CanvasNetTool_Info_Requested_DescribesFile()
    {
        // Arrange: a BMP
        using var directory = new TempDirectory();
        var input = FixtureFactory.WriteSource(directory.Path, "bmp");

        // Act: run the info command as a real process, as text and as JSON
        var textExitCode = Runner.Run(out var text, "dotnet", _dllPath, "info", input);
        var jsonExitCode = Runner.Run(out var json, "dotnet", _dllPath, "info", input, "--json");

        // Assert: the text line names the format and size; the document has the same facts
        Assert.Equal(0, textExitCode);
        Assert.StartsWith($"{input}: bmp, 12x8 px", text);
        Assert.Equal(0, jsonExitCode);
        using var document = JsonDocument.Parse(json);
        Assert.Equal("info", document.RootElement.GetProperty("command").GetString());
        Assert.Equal("bmp", document.RootElement.GetProperty("input").GetProperty("format").GetString());
        Assert.Equal(12, document.RootElement.GetProperty("image").GetProperty("width").GetInt32());
        Assert.Equal(8, document.RootElement.GetProperty("image").GetProperty("height").GetInt32());
    }

    /// <summary>
    ///     Test that every raster format, SVG, and document can be read, by rendering each to a PNG.
    /// </summary>
    [Fact]
    public void CanvasNetTool_InputFormats_EveryFormat_AreReadable()
    {
        // Arrange: a source file of every kind
        using var directory = new TempDirectory();

        foreach (var (key, _) in FixtureFactory.Sources)
        {
            var input = FixtureFactory.WriteSource(directory.Path, key);
            var output = directory.Combine($"{key}.png");

            // Act: render it in-process
            var (exitCode, stdOut, stdErr) = ToolHost.Invoke("render", input, "-o", output);

            // Assert: success, and the output has the size the source has
            Assert.Equal(0, exitCode);
            Assert.Equal(string.Empty, stdErr);
            Assert.StartsWith("wrote ", stdOut);
            var info = SourceLoader.Probe(input);
            using var image = PngCodec.Load(output);
            Assert.Equal((info.Width, info.Height), (image.Width, image.Height));
        }
    }

    /// <summary>
    ///     Test that the output format follows the extension, and the format option overrides it.
    /// </summary>
    [Fact]
    public void CanvasNetTool_OutputFormats_ExtensionAndFormatOption_SelectFormat()
    {
        // Arrange: a PNG input
        using var directory = new TempDirectory();
        var input = FixtureFactory.WriteSource(directory.Path, "png");

        foreach (var (extension, name) in new[] { (".png", "png"), (".jpg", "jpeg"), (".jpeg", "jpeg"), (".bmp", "bmp"), (".tif", "tiff"), (".tiff", "tiff") })
        {
            // Act: render to the extension
            var (exitCode, stdOut, _) = ToolHost.Invoke("render", input, "-o", directory.Combine("out" + extension), "--json");

            // Assert: the format named in the result
            Assert.Equal(0, exitCode);
            using var document = JsonDocument.Parse(stdOut);
            Assert.Equal(name, document.RootElement.GetProperty("outputs")[0].GetProperty("format").GetString());
        }

        // Act: the format option on an output with another extension
        var (optionExitCode, optionOut, _) = ToolHost.Invoke("render", input, "-o", directory.Combine("out.png"), "--format", "bmp", "--json");

        // Assert: the option wins, and the file is a BMP
        Assert.Equal(0, optionExitCode);
        using var optionDocument = JsonDocument.Parse(optionOut);
        Assert.Equal("bmp", optionDocument.RootElement.GetProperty("outputs")[0].GetProperty("format").GetString());
        using var decoded = BmpCodec.Load(directory.Combine("out.png"));
        Assert.Equal(FixtureFactory.Width, decoded.Width);
    }

    /// <summary>
    ///     Test the overwrite defaults: an existing output is replaced, no-clobber refuses, and the input is never the output.
    /// </summary>
    [Fact]
    public void CanvasNetTool_Defaults_ExistingOutputAndSameFile_FollowPolicy()
    {
        // Arrange: an input and an existing output
        using var directory = new TempDirectory();
        var input = FixtureFactory.WriteSource(directory.Path, "png");
        var output = directory.Combine("out.png");
        File.WriteAllText(output, "old");

        // Act
        var (refusedCode, _, refusedErr) = ToolHost.Invoke("render", input, "-o", output, "--no-clobber");
        var keptContent = File.ReadAllText(output);
        var (overwriteCode, _, _) = ToolHost.Invoke("render", input, "-o", output);
        var (sameCode, _, sameErr) = ToolHost.Invoke("render", input, "-o", input);

        // Assert: refused with output-exists and kept; overwritten by default; the input as output is refused
        Assert.Equal(1, refusedCode);
        Assert.Contains("Error: output-exists:", refusedErr);
        Assert.Equal("old", keptContent);
        Assert.Equal(0, overwriteCode);
        Assert.True(new FileInfo(output).Length > 3);
        Assert.Equal(1, sameCode);
        Assert.Contains("Error: same-input-output:", sameErr);
    }

    /// <summary>
    ///     Test that transparency is flattened over white for SVG sources and for JPEG output, and kept for PNG.
    /// </summary>
    [Fact]
    public void CanvasNetTool_Defaults_Transparency_FlattenedOverWhiteForSvgAndJpeg()
    {
        // Arrange: the SVG fixture and a PNG with a fully transparent edge
        using var directory = new TempDirectory();
        var svg = FixtureFactory.FixturePath("shapes.svg");
        var translucent = directory.Combine("translucent.png");
        using (var surface = FixtureFactory.CreateTranslucent())
        {
            PngCodec.Save(surface, translucent);
        }

        // Act
        ToolHost.Invoke("render", svg, "-o", directory.Combine("svg.png"));
        ToolHost.Invoke("render", translucent, "-o", directory.Combine("kept.png"));
        ToolHost.Invoke("render", translucent, "-o", directory.Combine("flat.jpg"));

        // Assert: white for the SVG, alpha kept for the PNG output, white for the JPEG output
        using var fromSvg = PngCodec.Load(directory.Combine("svg.png"));
        using var kept = PngCodec.Load(directory.Combine("kept.png"));
        using var flat = JpegCodec.Load(directory.Combine("flat.jpg"));
        Assert.Equal(new Rgba32(255, 255, 255, 255), fromSvg[5, 5]);
        Assert.Equal(0, kept[FixtureFactory.Width - 1, 0].A);
        Assert.InRange(flat[FixtureFactory.Width - 1, 0].R, 240, 255);
        Assert.Equal(255, flat[FixtureFactory.Width - 1, 0].A);
    }

    /// <summary>
    ///     Test that a JPEG is turned upright according to its EXIF orientation by default.
    /// </summary>
    [Fact]
    public void CanvasNetTool_Defaults_JpegWithExif_IsTurnedUpright()
    {
        // Arrange: a 12x8 JPEG with the EXIF orientation 8 (rotate 90 degrees counter-clockwise)
        using var directory = new TempDirectory();
        var input = directory.Combine("camera.jpg");
        using (var surface = FixtureFactory.CreateGradient())
        using (var stream = new MemoryStream())
        {
            JpegCodec.Save(surface, stream);
            File.WriteAllBytes(input, FixtureFactory.InsertExifOrientation(stream.ToArray(), 8, false));
        }

        // Act
        var (exitCode, _, _) = ToolHost.Invoke("render", input, "-o", directory.Combine("upright.png"));
        ToolHost.Invoke("render", input, "--no-auto-orient", "-o", directory.Combine("stored.png"));

        // Assert: 8x12 upright, 12x8 as stored, and the upright pixels are the stored ones turned
        Assert.Equal(0, exitCode);
        using var upright = PngCodec.Load(directory.Combine("upright.png"));
        using var stored = PngCodec.Load(directory.Combine("stored.png"));
        Assert.Equal((8, 12), (upright.Width, upright.Height));
        Assert.Equal((12, 8), (stored.Width, stored.Height));
        using var expected = stored.ApplyExifOrientation(8);
        SurfaceAssert.Equal(expected, upright);
    }

    /// <summary>
    ///     Test that an image larger than 8192 pixels is refused from its header, as an expected error.
    /// </summary>
    [Fact]
    public void CanvasNetTool_Defaults_OversizedInput_IsRefusedBeforeDecoding()
    {
        // Arrange: a PNG that declares 9000x9000 pixels
        using var directory = new TempDirectory();
        var input = directory.Combine("huge.png");
        File.WriteAllBytes(input, FixtureFactory.CreatePngHeaderOnly(9000, 9000));
        var output = directory.Combine("out.png");

        // Act
        var (exitCode, stdOut, stdErr) = ToolHost.Invoke("render", input, "-o", output, "--json");

        // Assert: exit code 1, a size-limit error document and message, and no output
        Assert.Equal(1, exitCode);
        using var document = JsonDocument.Parse(stdOut);
        Assert.Equal("size-limit", document.RootElement.GetProperty("error").GetProperty("code").GetString());
        Assert.Contains("Error: size-limit:", stdErr);
        Assert.False(File.Exists(output));
    }

    /// <summary>
    ///     Test that the same input and options give the same output bytes on every run.
    /// </summary>
    [Fact]
    public void CanvasNetTool_Determinism_SameInputTwice_WritesIdenticalBytes()
    {
        // Arrange: inputs of every vector kind and two raster kinds, and the output formats
        using var directory = new TempDirectory();
        var inputs = new[]
        {
            FixtureFactory.WriteSource(directory.Path, "png"),
            FixtureFactory.WriteSource(directory.Path, "jpeg"),
            FixtureFactory.WriteSource(directory.Path, "svg"),
            FixtureFactory.WriteSource(directory.Path, "pdf"),
            FixtureFactory.WriteSource(directory.Path, "pptx"),
            FixtureFactory.WriteSource(directory.Path, "vsdx"),
            FixtureFactory.WriteSource(directory.Path, "scad")
        };

        foreach (var input in inputs)
        {
            foreach (var extension in new[] { ".png", ".jpg", ".bmp", ".tif" })
            {
                // Act: render twice with the same options
                var first = directory.Combine("first" + extension);
                var second = directory.Combine("second" + extension);
                Assert.Equal(0, ToolHost.Invoke("render", input, "--width", "20", "-o", first).ExitCode);
                Assert.Equal(0, ToolHost.Invoke("render", input, "--width", "20", "-o", second).ExitCode);

                // Assert: the same bytes
                Assert.Equal(File.ReadAllBytes(first), File.ReadAllBytes(second));
            }
        }
    }

    /// <summary>
    ///     Test that a missing, unsupported, truncated, or corrupt input of any format is an expected error, never an unexpected one.
    /// </summary>
    [Fact]
    public void CanvasNetTool_InputErrors_BadInputs_AreReportedAsExpectedErrors()
    {
        // Arrange: a missing file, a file of an unknown format, and a truncated file and garbage of every kind
        using var directory = new TempDirectory();
        var cases = new List<(string Input, string Code)>
        {
            (directory.Combine("missing.png"), "input-not-found")
        };
        var text = directory.Combine("notes.txt");
        File.WriteAllText(text, "notes");
        cases.Add((text, "unsupported-format"));
        foreach (var (key, extension) in FixtureFactory.Sources)
        {
            // A model or a diagram is text: a truncated one is usually still valid, so only the garbage case applies to it; a
            // truncated equation is unclosed XML, a MathML error
            if (key is not "scad" and not "mermaid" and not "plantuml")
            {
                var truncated = FixtureFactory.WriteSource(directory.Path, key);
                File.WriteAllBytes(truncated, File.ReadAllBytes(truncated)[..16]);
                var renamed = directory.Combine($"truncated-{key}{extension}");
                File.Move(truncated, renamed);
                cases.Add((renamed, key switch { "vega-lite" => "vega-lite-error", "mathml" => "mathml-error", _ => "corrupt-input" }));
            }

            var garbage = directory.Combine($"garbage-{key}{extension}");
            File.WriteAllBytes(garbage, FixtureFactory.CreateGarbage(200));
            cases.Add((garbage, key switch { "scad" => "scad-error", "vega-lite" => "vega-lite-error", "mermaid" => "mermaid-error", "plantuml" => "plantuml-error", "mathml" => "mathml-error", _ => "corrupt-input" }));
        }

        foreach (var (input, code) in cases)
        {
            // Act: render it in-process; an unexpected exception would escape and fail the test
            var (exitCode, stdOut, stdErr) = ToolHost.Invoke("render", input, "-o", directory.Combine("out.png"), "--json");

            // Assert: exit code 1, the error code in the message and in the document, and no output
            Assert.Equal(1, exitCode);
            Assert.Contains($"Error: {code}:", stdErr);
            using var document = JsonDocument.Parse(stdOut);
            Assert.Equal(code, document.RootElement.GetProperty("error").GetProperty("code").GetString());
            Assert.False(File.Exists(directory.Combine("out.png")));
        }
    }

    /// <summary>
    ///     Test that every document can be written as every output format, for a chosen page and resolution.
    /// </summary>
    [Fact]
    public void CanvasNetTool_Documents_EveryFormat_WritesDecodableFile()
    {
        // Arrange: the three documents, whose second pages are 96x144, 360x270, and 216x288 points
        using var directory = new TempDirectory();
        var expectedSizes = new Dictionary<string, (int Width, int Height)>
        {
            ["pdf"] = (96, 144),
            ["pptx"] = (360, 270),
            ["vsdx"] = (216, 288)
        };

        foreach (var (key, size) in expectedSizes)
        {
            var input = FixtureFactory.WriteSource(directory.Path, key);
            foreach (var extension in new[] { ".png", ".jpg", ".bmp", ".tif" })
            {
                var output = directory.Combine($"{key}-page2{extension}");

                // Act: render page 2 at 72 dots per inch, which is one pixel per point
                var (exitCode, stdOut, stdErr) = ToolHost.Invoke("render", input, "--page", "2", "--dpi", "72", "-o", output);

                // Assert: success with one line, and a file of the size of the page
                Assert.Equal(0, exitCode);
                Assert.Equal(string.Empty, stdErr);
                Assert.EndsWith($"from {input} page 2", stdOut.TrimEnd());
                using var image = SurfaceAssert.Load(output);
                Assert.Equal(size, (image.Width, image.Height));
            }
        }
    }

    /// <summary>
    ///     Test that the tool, run as a real process, renders a chosen page of a PDF at a chosen resolution.
    /// </summary>
    [Fact]
    public void CanvasNetTool_Documents_RenderPageAndDpi_WritesPageAtSize()
    {
        // Arrange: the PDF and an output path
        using var directory = new TempDirectory();
        var input = FixtureFactory.WriteSource(directory.Path, "pdf");
        var output = directory.Combine("page.png");

        // Act: run the render command as a real process for page 1 at twice the default resolution
        var exitCode = Runner.Run(out var text, "dotnet", _dllPath, "render", input, "--page", "1", "--dpi", "192", "-o", output);

        // Assert: one line that names the page, and the page at 384x256 with its shapes where the document puts them
        Assert.Equal(0, exitCode);
        Assert.Equal($"wrote {output} (384x256 png, {new FileInfo(output).Length} bytes) from {input} page 1", text.TrimEnd());
        using var image = PngCodec.Load(output);
        Assert.Equal((384, 256), (image.Width, image.Height));
        Assert.Equal(new Rgba32(255, 0, 0, 255), image[40, 40]);
        Assert.Equal(new Rgba32(0, 0, 255, 255), image[340, 220]);
        Assert.Equal(new Rgba32(255, 255, 255, 255), image[340, 40]);
    }

    /// <summary>
    ///     Test that every page of every document is rendered in one run, each to a file named after its page.
    /// </summary>
    [Fact]
    public void CanvasNetTool_Documents_AllPages_WritesEveryPage()
    {
        // Arrange: the three documents
        using var directory = new TempDirectory();

        foreach (var key in new[] { "pdf", "pptx", "vsdx" })
        {
            var input = FixtureFactory.WriteSource(directory.Path, key);

            // Act: render every page into a directory
            var (exitCode, stdOut, _) = ToolHost.Invoke("render", input, "--all-pages", "-o", directory.Combine(key + "-out", "{page}.png"), "--json");

            // Assert: two outputs, one for each page, which exist and decode to the size of their page
            Assert.Equal(0, exitCode);
            using var document = JsonDocument.Parse(stdOut);
            var outputs = document.RootElement.GetProperty("outputs").EnumerateArray().ToList();
            Assert.Equal(2, outputs.Count);
            var info = SourceLoader.Probe(input);
            for (var page = 1; page <= 2; page++)
            {
                using var image = PngCodec.Load(directory.Combine(key + "-out", $"{page}.png"));
                Assert.Equal((info.Pages[page - 1].Width, info.Pages[page - 1].Height), (image.Width, image.Height));
                Assert.Equal(page, outputs[page - 1].GetProperty("page").GetInt32());
            }
        }
    }

    /// <summary>
    ///     Test that the info command describes the pages of a document as text and as JSON.
    /// </summary>
    [Fact]
    public void CanvasNetTool_Info_DocumentPages_DescribesPages()
    {
        // Arrange: the PDF
        using var directory = new TempDirectory();
        var input = FixtureFactory.WriteSource(directory.Path, "pdf");

        // Act: run the info command as a real process for every page, as text and as JSON
        var textExitCode = Runner.Run(out var text, "dotnet", _dllPath, "info", input, "--all-pages");
        var jsonExitCode = Runner.Run(out var json, "dotnet", _dllPath, "info", input, "--page", "2", "--json");

        // Assert: the text lists the page count and both pages; the JSON describes page 2 of 2
        Assert.Equal(0, textExitCode);
        Assert.Contains(": pdf, 2 pages,", text);
        Assert.Contains("page 1: 192x128 px at 96 dpi (144x96 pt), rotation 0", text);
        Assert.Contains("page 2: 128x192 px at 96 dpi (96x144 pt), rotation 90", text);
        Assert.Equal(0, jsonExitCode);
        using var document = JsonDocument.Parse(json);
        var pdf = document.RootElement.GetProperty("document");
        Assert.Equal(2, pdf.GetProperty("pageCount").GetInt32());
        var page = Assert.Single(pdf.GetProperty("pages").EnumerateArray());
        Assert.Equal(2, page.GetProperty("page").GetInt32());
        Assert.Equal(90, page.GetProperty("rotation").GetInt32());
    }

    /// <summary>
    ///     Test that a page is rendered over white by default, keeps transparency on request, and is flattened for JPEG.
    /// </summary>
    [Fact]
    public void CanvasNetTool_Defaults_DocumentBackground_WhiteUnlessTransparent()
    {
        // Arrange: the three documents, and a pixel of each that the document does not paint
        using var directory = new TempDirectory();
        var unpainted = new Dictionary<string, (int X, int Y)>
        {
            ["pdf"] = (170, 20),
            ["pptx"] = (400, 180),
            ["vsdx"] = (300, 250)
        };

        foreach (var (key, (x, y)) in unpainted)
        {
            var input = FixtureFactory.WriteSource(directory.Path, key);

            // Act
            ToolHost.Invoke("render", input, "-o", directory.Combine(key + ".png"));
            ToolHost.Invoke("render", input, "--background", "transparent", "-o", directory.Combine(key + "-transparent.png"));
            ToolHost.Invoke("render", input, "--background", "transparent", "-o", directory.Combine(key + ".jpg"));

            // Assert: white by default, transparent when asked, and white again in the JPEG, which has no transparency
            using var white = PngCodec.Load(directory.Combine(key + ".png"));
            using var transparent = PngCodec.Load(directory.Combine(key + "-transparent.png"));
            using var jpeg = JpegCodec.Load(directory.Combine(key + ".jpg"));
            Assert.Equal(new Rgba32(255, 255, 255, 255), white[x, y]);
            Assert.Equal(0, transparent[x, y].A);
            Assert.InRange(jpeg[x, y].R, 240, 255);
        }
    }

    /// <summary>
    ///     Test that a model and the two kinds of diagram are rendered over white by default, the default the viewer
    ///     library shares, and keep transparency on request.
    /// </summary>
    [Fact]
    public void CanvasNetTool_Defaults_ModelAndDiagramBackground_WhiteUnlessTransparent()
    {
        // Arrange: a model and two diagrams whose top-left corner nothing paints
        using var directory = new TempDirectory();
        var sources = new Dictionary<string, string>
        {
            ["cube.scad"] = "cube(10);\n",
            ["flow.mmd"] = "flowchart LR\n  A --> B\n",
            ["seq.puml"] = "@startuml\nAlice -> Bob : hi\n@enduml\n"
        };

        foreach (var (name, content) in sources)
        {
            var input = FixtureFactory.WriteText(directory.Path, name, content);

            // Act
            ToolHost.Invoke("render", input, "-o", directory.Combine(name + ".png"));
            ToolHost.Invoke("render", input, "--background", "transparent", "-o", directory.Combine(name + "-transparent.png"));

            // Assert: white by default, transparent when asked
            using var white = PngCodec.Load(directory.Combine(name + ".png"));
            using var transparent = PngCodec.Load(directory.Combine(name + "-transparent.png"));
            Assert.Equal(new Rgba32(255, 255, 255, 255), white[0, 0]);
            Assert.Equal(0, transparent[0, 0].A);
        }
    }

    /// <summary>
    ///     Test that features the libraries cannot draw are reported in the diagnostics of the result, and that the strict
    ///     option turns them into an error.
    /// </summary>
    [Fact]
    public void CanvasNetTool_Documents_UnsupportedFeature_ReportedAndStrictFails()
    {
        // Arrange: a presentation with an EMF picture and a drawing with a geometry row of an unknown kind
        using var directory = new TempDirectory();
        var pptx = directory.Combine("deck.pptx");
        File.WriteAllBytes(pptx, FixtureFactory.CreatePptx(withMetafile: true));
        var vsdx = directory.Combine("drawing.vsdx");
        File.WriteAllBytes(vsdx, FixtureFactory.CreateVsdx(withUnsupportedShape: true));

        foreach (var (input, source) in new[] { (pptx, "pptx"), (vsdx, "vsdx") })
        {
            // Act: render it as is, and strictly
            var (exitCode, stdOut, _) = ToolHost.Invoke("render", input, "-o", directory.Combine("tolerant.png"), "--json");
            var (strictCode, strictOut, strictErr) = ToolHost.Invoke("render", input, "--strict", "-o", directory.Combine($"{source}-strict.png"), "--json");

            // Assert: the image is written with one note; strict mode writes nothing and says unsupported-feature
            Assert.Equal(0, exitCode);
            using var document = JsonDocument.Parse(stdOut);
            var note = Assert.Single(document.RootElement.GetProperty("diagnostics").EnumerateArray());
            Assert.Equal(source, note.GetProperty("source").GetString());
            Assert.Equal(1, strictCode);
            Assert.Contains("Error: unsupported-feature:", strictErr);
            using var error = JsonDocument.Parse(strictOut);
            Assert.Equal("unsupported-feature", error.RootElement.GetProperty("error").GetProperty("code").GetString());
            Assert.False(File.Exists(directory.Combine($"{source}-strict.png")));
        }
    }

    /// <summary>
    ///     Test that a page that does not exist, an archive that is not a presentation or a drawing, a package with a broken part,
    ///     and an unsupported PDF are expected errors, never unexpected ones.
    /// </summary>
    [Fact]
    public void CanvasNetTool_InputErrors_DocumentMistakes_AreReportedAsExpectedErrors()
    {
        // Arrange: each mistake, and the error code it must produce
        using var directory = new TempDirectory();
        var pdf = FixtureFactory.WriteSource(directory.Path, "pdf");
        var word = directory.Combine("letter.pptx");
        File.WriteAllBytes(word, FixtureFactory.CreateZip([("word/document.xml", "<w:document/>"u8.ToArray())]));
        var brokenSlide = directory.Combine("broken.pptx");
        File.WriteAllBytes(brokenSlide, FixtureFactory.ReplaceZipEntry(FixtureFactory.CreatePptx(), "ppt/slides/slide1.xml", "<broken"));
        var brokenPage = directory.Combine("broken.vsdx");
        File.WriteAllBytes(brokenPage, FixtureFactory.ReplaceZipEntry(FixtureFactory.CreateVsdx(), "visio/pages/page1.xml", "<broken"));
        var encrypted = directory.Combine("encrypted.pdf");
        File.WriteAllBytes(encrypted, FixtureFactory.CreatePdf(encrypted: true));
        var unsupportedShape = directory.Combine("shape.pptx");
        File.WriteAllBytes(unsupportedShape, FixtureFactory.CreatePptx(withUnsupportedShape: true));
        (string[] Args, string Code)[] cases =
        [
            ([pdf, "--page", "3"], "page-out-of-range"),
            ([word], "unsupported-format"),
            ([brokenSlide], "corrupt-input"),
            ([brokenPage], "corrupt-input"),
            ([encrypted], "unsupported-feature"),
            ([unsupportedShape], "unsupported-feature"),
            ([pdf, "--page", "1", "--all-pages"], "usage-error")
        ];

        foreach (var (args, code) in cases)
        {
            // Act: render it in-process; an unexpected exception would escape and fail the test
            var (exitCode, stdOut, stdErr) = ToolHost.Invoke(["render", .. args, "-o", directory.Combine("out.png"), "--json"]);

            // Assert: exit code 1, the code in the message and in the document, and no output
            Assert.Equal(1, exitCode);
            Assert.Contains($"Error: {code}:", stdErr);
            using var document = JsonDocument.Parse(stdOut);
            Assert.Equal(code, document.RootElement.GetProperty("error").GetProperty("code").GetString());
            Assert.False(File.Exists(directory.Combine("out.png")));
        }
    }

    /// <summary>
    ///     Test that the tool, run as a real process, renders a model from a named view with a variable set, and reports what it drew.
    /// </summary>
    [Fact]
    public void CanvasNetTool_Scad_RenderAsProcess_WritesImageAndReportsOptions()
    {
        // Arrange: the model fixture and an output path
        using var directory = new TempDirectory();
        var input = FixtureFactory.WriteSource(directory.Path, "scad");
        var output = directory.Combine("top.png");

        // Act: run the render command as a real process, from the top, with the width variable set
        var exitCode = Runner.Run(out var text, "dotnet", _dllPath, "render", input, "--view", "top", "-D", "width=30", "--size", "120x120", "-o", output, "--json");

        // Assert: one JSON document that names the view, the variable, and the output, and an image of the block with its hole
        Assert.Equal(0, exitCode);
        using var document = JsonDocument.Parse(text);
        var render = document.RootElement.GetProperty("operations")[0];
        Assert.Equal("top", render.GetProperty("view").GetString());
        Assert.Equal(["width=30"], render.GetProperty("defines").EnumerateArray().Select(e => e.GetString()));
        Assert.Equal("scad", document.RootElement.GetProperty("input").GetProperty("format").GetString());
        using var image = PngCodec.Load(output);
        Assert.Equal((120, 120), (image.Width, image.Height));
        var white = new Rgba32(255, 255, 255, 255);
        Assert.Equal(white, image[60, 60]);
        Assert.NotEqual(white, image[60, 50]);
    }

    /// <summary>
    ///     Test that every named view of a model is written, that the views differ, and that each is the same on a second run.
    /// </summary>
    [Fact]
    public void CanvasNetTool_Scad_NamedViews_WriteDistinctDeterministicImages()
    {
        // Arrange: a model that looks different from every side
        using var directory = new TempDirectory();
        var input = FixtureFactory.WriteText(directory.Path, "model.scad", FixtureFactory.AsymmetricModel);
        var seen = new HashSet<string>();

        foreach (var view in new[] { "iso", "front", "back", "left", "right", "top", "bottom" })
        {
            // Act: render the view twice
            var first = directory.Combine($"{view}-1.png");
            var second = directory.Combine($"{view}-2.png");
            Assert.Equal(0, ToolHost.Invoke("render", input, "--view", view, "--size", "64x64", "-o", first).ExitCode);
            Assert.Equal(0, ToolHost.Invoke("render", input, "--view", view, "--size", "64x64", "-o", second).ExitCode);

            // Assert: the same bytes both times, and a picture no other view has
            var bytes = File.ReadAllBytes(first);
            Assert.Equal(bytes, File.ReadAllBytes(second));
            Assert.True(seen.Add(Convert.ToBase64String(bytes)), $"The {view} view repeats another view");
        }
    }

    /// <summary>
    ///     Test that a model can be written as every output format.
    /// </summary>
    [Fact]
    public void CanvasNetTool_Scad_OutputFormats_WriteDecodableFiles()
    {
        // Arrange: the model fixture
        using var directory = new TempDirectory();
        var input = FixtureFactory.WriteSource(directory.Path, "scad");

        foreach (var extension in new[] { ".png", ".jpg", ".bmp", ".tif" })
        {
            var output = directory.Combine("model" + extension);

            // Act
            var (exitCode, stdOut, stdErr) = ToolHost.Invoke("render", input, "--size", "48x48", "-o", output);

            // Assert: success with one line, and a file of the size with the model in the middle
            Assert.Equal(0, exitCode);
            Assert.Equal(string.Empty, stdErr);
            Assert.EndsWith($"from {input}", stdOut.TrimEnd());
            using var image = SurfaceAssert.Load(output);
            Assert.Equal((48, 48), (image.Width, image.Height));
            Assert.NotEqual(new Rgba32(255, 255, 255, 255), image[24, 24]);
        }
    }

    /// <summary>
    ///     Test that the info command describes a model as text and as JSON, run as a real process.
    /// </summary>
    [Fact]
    public void CanvasNetTool_Scad_Info_DescribesModel()
    {
        // Arrange: the model fixture
        using var directory = new TempDirectory();
        var input = FixtureFactory.WriteSource(directory.Path, "scad");

        // Act: run the info command as a real process, as text and as JSON
        var textExitCode = Runner.Run(out var text, "dotnet", _dllPath, "info", input);
        var jsonExitCode = Runner.Run(out var json, "dotnet", _dllPath, "info", input, "--json");

        // Assert: the counts and the names, in both forms
        Assert.Equal(0, textExitCode);
        Assert.StartsWith($"{input}: scad, 1 module, 1 function, 0 include/use directives", text);
        Assert.Contains("  module block", text);
        Assert.Contains("  function half", text);
        Assert.Equal(0, jsonExitCode);
        using var document = JsonDocument.Parse(json);
        var model = document.RootElement.GetProperty("model");
        Assert.Equal(["block"], model.GetProperty("modules").EnumerateArray().Select(e => e.GetString()));
        Assert.Equal(["half"], model.GetProperty("functions").EnumerateArray().Select(e => e.GetString()));
        Assert.Equal(0, model.GetProperty("directives").GetArrayLength());
    }

    /// <summary>
    ///     Test that the echo output, warnings, and unsupported features of a model are reported in the JSON result.
    /// </summary>
    [Fact]
    public void CanvasNetTool_Scad_Diagnostics_AreReportedInJson()
    {
        // Arrange: a model that echoes, warns, and uses an unsupported module
        using var directory = new TempDirectory();
        var input = FixtureFactory.WriteText(directory.Path, "noisy.scad", "echo(\"hello\", 3);\nmissing();\nsurface(\"A\");\ncube(1);\n");

        // Act
        var (exitCode, stdOut, _) = ToolHost.Invoke("render", input, "--size", "16x16", "-o", directory.Combine("o.png"), "--json");

        // Assert: the echo line and the two notes, and success
        Assert.Equal(0, exitCode);
        using var document = JsonDocument.Parse(stdOut);
        Assert.Equal(["ECHO: \"hello\", 3"], document.RootElement.GetProperty("echo").EnumerateArray().Select(e => e.GetString()));
        Assert.Equal(
            ["scad-warning", "scad-module-surface"],
            document.RootElement.GetProperty("diagnostics").EnumerateArray().Select(d => d.GetProperty("code").GetString()));
    }

    /// <summary>
    ///     Test that the anchors of a model are listed in the JSON result of the tool, in echo order, with pixels that
    ///     follow the pixel steps of the command line, and that no other input and no text output gets them.
    /// </summary>
    [Fact]
    public void CanvasNetTool_Scad_Anchors_AreReportedInJsonAndFollowThePixelSteps()
    {
        // Arrange: a box seen from the top with an anchor on its upper left corner, and a malformed declaration
        using var directory = new TempDirectory();
        var input = FixtureFactory.WriteText(
            directory.Path,
            "part.scad",
            "cube([40, 20, 10]);\necho(\"anchor\", \"corner\", [0, 20, 10]);\necho(\"anchor\", \"bad\", [1]);\n");

        // Act: the plain render, the same render flipped and padded, and the text mode
        var plain = ToolHost.Invoke("render", input, "--view", "top", "--size", "400x200", "-o", directory.Combine("a.png"), "--json");
        var moved = ToolHost.Invoke("render", input, "--view", "top", "--size", "400x200", "--flip", "h", "--pad", "10", "-o", directory.Combine("b.png"), "--json");
        var text = ToolHost.Invoke("render", input, "--view", "top", "--size", "400x200", "-o", directory.Combine("c.png"));

        // Assert: the corner is on the left of the box in the plain render and on the right after the flip, shifted by the border
        Assert.Equal(0, plain.ExitCode);
        Assert.Equal(0, moved.ExitCode);
        using var plainDocument = JsonDocument.Parse(plain.StdOut);
        using var movedDocument = JsonDocument.Parse(moved.StdOut);
        var plainAnchor = Assert.Single(plainDocument.RootElement.GetProperty("anchors").EnumerateArray());
        var movedAnchor = Assert.Single(movedDocument.RootElement.GetProperty("anchors").EnumerateArray());
        Assert.Equal("corner", plainAnchor.GetProperty("name").GetString());
        var x = plainAnchor.GetProperty("pixel")[0].GetDouble();
        var y = plainAnchor.GetProperty("pixel")[1].GetDouble();
        Assert.Equal(400 - x + 10, movedAnchor.GetProperty("pixel")[0].GetDouble(), 0.01);
        Assert.Equal(y + 10, movedAnchor.GetProperty("pixel")[1].GetDouble(), 0.01);
        Assert.True(movedAnchor.GetProperty("inside").GetBoolean());
        Assert.Contains(
            plainDocument.RootElement.GetProperty("diagnostics").EnumerateArray(),
            d => d.GetProperty("message").GetString()!.Contains("scad-anchor-invalid:", StringComparison.Ordinal));

        // Text mode writes its one line and nothing about anchors on standard output
        Assert.Equal(0, text.ExitCode);
        Assert.DoesNotContain("anchor", text.StdOut, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Test that include and use are read relative to the folder of the model: the parts below it render, a part
    ///     in the parent folder renders under the default file-access policy (like OpenSCAD), and a missing include
    ///     fails with a scad error and writes nothing.
    /// </summary>
    [Fact]
    public void CanvasNetTool_Scad_Includes_AreReadRelativeToTheModelFolder()
    {
        // Arrange: a model with an include and a use below its folder, one that names a missing file, and one that leaves its folder
        using var directory = new TempDirectory();
        var good = FixtureFactory.WriteText(directory.Path, "model/model.scad", "include <lib/part.scad>\nuse <lib/fn.scad>\nblock(f(3));\n");
        FixtureFactory.WriteText(directory.Path, "model/lib/part.scad", "module block(s) { cube(s); }\n");
        FixtureFactory.WriteText(directory.Path, "model/lib/fn.scad", "function f(x) = x * 2;\n");
        var missing = FixtureFactory.WriteText(directory.Path, "model/missing.scad", "include <nothing.scad>\ncube(1);\n");
        FixtureFactory.WriteText(directory.Path, "secret.scad", "module secret() { cube(1); }\n");
        var outside = FixtureFactory.WriteText(directory.Path, "model/outside.scad", "include <../secret.scad>\nsecret();\n");

        // Act
        var accepted = ToolHost.Invoke("render", good, "--size", "16x16", "-o", directory.Combine("good.png"), "--json");
        var refusedMissing = ToolHost.Invoke("render", missing, "--size", "16x16", "-o", directory.Combine("missing.png"), "--json");
        var acceptedOutside = ToolHost.Invoke("render", outside, "--size", "16x16", "-o", directory.Combine("outside.png"), "--json");

        // Assert: the models with their parts render without notes; the missing include fails with a scad error and
        // writes nothing
        foreach (var (result, name) in new[] { (accepted, "good"), (acceptedOutside, "outside") })
        {
            Assert.Equal(0, result.ExitCode);
            using var document = JsonDocument.Parse(result.StdOut);
            Assert.Equal(0, document.RootElement.GetProperty("diagnostics").GetArrayLength());
            Assert.True(File.Exists(directory.Combine($"{name}.png")));
        }

        Assert.Equal(1, refusedMissing.ExitCode);
        Assert.Contains("Error: scad-error:", refusedMissing.StdErr);
        using var error = JsonDocument.Parse(refusedMissing.StdOut);
        Assert.Equal("scad-error", error.RootElement.GetProperty("error").GetProperty("code").GetString());
        Assert.False(File.Exists(directory.Combine("missing.png")));
    }

    /// <summary>
    ///     Test that under <c>--file-access roots</c> include and use are read from the folder of the model and below it,
    ///     and that an include outside it is the error <c>file-access-denied</c> that writes nothing.
    /// </summary>
    [Fact]
    public void CanvasNetTool_Scad_Includes_AreReadFromTheModelFolderOnly()
    {
        // Arrange: a model with an include and a use below its folder, and one that leaves its folder
        using var directory = new TempDirectory();
        var good = FixtureFactory.WriteText(directory.Path, "model/model.scad", "include <lib/part.scad>\nuse <lib/fn.scad>\nblock(f(3));\n");
        FixtureFactory.WriteText(directory.Path, "model/lib/part.scad", "module block(s) { cube(s); }\n");
        FixtureFactory.WriteText(directory.Path, "model/lib/fn.scad", "function f(x) = x * 2;\n");
        FixtureFactory.WriteText(directory.Path, "secret.scad", "module secret() { cube(1); }\n");
        var outside = FixtureFactory.WriteText(directory.Path, "model/outside.scad", "include <../secret.scad>\nsecret();\n");

        // Act
        var accepted = ToolHost.Invoke("render", good, "--file-access", "roots", "--size", "16x16", "-o", directory.Combine("good.png"), "--json");
        var refused = ToolHost.Invoke("render", outside, "--file-access", "roots", "--size", "16x16", "-o", directory.Combine("outside.png"), "--json");

        // Assert: the model with its parts renders without notes; the outside include fails and writes nothing
        Assert.Equal(0, accepted.ExitCode);
        using (var document = JsonDocument.Parse(accepted.StdOut))
        {
            Assert.Equal(0, document.RootElement.GetProperty("diagnostics").GetArrayLength());
        }

        Assert.Equal(1, refused.ExitCode);
        Assert.Contains("Error: file-access-denied:", refused.StdErr);
        using var error = JsonDocument.Parse(refused.StdOut);
        Assert.Equal("file-access-denied", error.RootElement.GetProperty("error").GetProperty("code").GetString());
        Assert.False(File.Exists(directory.Combine("outside.png")));
    }

    /// <summary>
    ///     Test that the mistakes a model can make (a syntax error, a missing include, a limit, an unsupported feature in
    ///     strict mode, bad options, garbage) are expected errors with the documented codes, never unexpected ones.
    /// </summary>
    [Fact]
    public void CanvasNetTool_Scad_ModelMistakes_AreReportedAsExpectedErrors()
    {
        // Arrange: each mistake, and the error code it must produce
        using var directory = new TempDirectory();
        var good = FixtureFactory.WriteSource(directory.Path, "scad");
        var syntax = FixtureFactory.WriteText(directory.Path, "syntax.scad", "cube(1);\ncube(;\n");
        var include = FixtureFactory.WriteText(directory.Path, "include.scad", "include <nothing.scad>\ncube(1);\n");
        var runaway = FixtureFactory.WriteText(directory.Path, "runaway.scad", "module m() { m(); }\nm();\n");
        var asserted = FixtureFactory.WriteText(directory.Path, "assert.scad", "assert(false, \"no\");\n");
        var text = FixtureFactory.WriteText(directory.Path, "text.scad", "surface(\"A\");\ncube(1);\n");
        var garbage = directory.Combine("garbage.scad");
        File.WriteAllBytes(garbage, FixtureFactory.CreateGarbage(300));
        (string[] Args, string Code)[] cases =
        [
            ([syntax], "scad-error"),
            ([include], "scad-error"),
            ([asserted], "scad-error"),
            ([garbage], "scad-error"),
            ([good, "--max-triangles", "1"], "budget-exceeded"),
            ([runaway], "budget-exceeded"),
            ([text, "--strict"], "unsupported-feature"),
            ([good, "--view", "side"], "usage-error"),
            ([good, "--elevation", "100"], "usage-error"),
            ([good, "-D", "width"], "usage-error"),
            ([good, "--max-triangles", "0"], "usage-error")
        ];

        foreach (var (args, code) in cases)
        {
            // Act: render it in-process; an unexpected exception would escape and fail the test
            var (exitCode, stdOut, stdErr) = ToolHost.Invoke(["render", .. args, "--size", "16x16", "-o", directory.Combine("out.png"), "--json"]);

            // Assert: exit code 1, one concise error line with the code, the code in the document, and no output
            Assert.Equal(1, exitCode);
            Assert.StartsWith($"Error: {code}:", stdErr);
            Assert.DoesNotContain("   at ", stdErr);
            using var document = JsonDocument.Parse(stdOut);
            Assert.Equal(code, document.RootElement.GetProperty("error").GetProperty("code").GetString());
            Assert.False(File.Exists(directory.Combine("out.png")));
        }
    }

    /// <summary>
    ///     Test that a render with several operations applies them left to right, in one decode and one encode, and
    ///     reports them in order, when run as a real process.
    /// </summary>
    [Fact]
    public void CanvasNetTool_Pipeline_MultiOpRender_AppliesOperationsInOrder()
    {
        // Arrange: the 12x8 gradient
        using var directory = new TempDirectory();
        var input = FixtureFactory.WriteSource(directory.Path, "png");
        var output = directory.Combine("out.png");

        // Act: crop the 8x6 block at 2,1; turn it 90 degrees (6x8); mirror it; shrink it to fit 3x3; add a border of 1
        var exitCode = Runner.Run(
            out var text,
            "dotnet",
            _dllPath,
            "render",
            input,
            "--crop",
            "2,1,8,6",
            "--rotate",
            "90",
            "--flip",
            "h",
            "--fit",
            "3x3",
            "--pad",
            "1",
            "--pad-color",
            "#ff0000",
            "-o",
            output,
            "--json");

        // Assert: success, the operations in order with the size after each, and the final image is 4x5 with a red border
        Assert.Equal(0, exitCode);
        using var document = JsonDocument.Parse(text);
        var operations = document.RootElement.GetProperty("operations").EnumerateArray().ToList();
        Assert.Equal(["crop", "rotate", "flip", "fit", "pad"], operations.Select(o => o.GetProperty("op").GetString()));
        Assert.Equal((6, 8), (operations[1].GetProperty("width").GetInt32(), operations[1].GetProperty("height").GetInt32()));
        Assert.Equal((2, 3), (operations[3].GetProperty("width").GetInt32(), operations[3].GetProperty("height").GetInt32()));
        using var image = PngCodec.Load(output);
        Assert.Equal((4, 5), (image.Width, image.Height));
        Assert.Equal(new Rgba32(255, 0, 0, 255), image[0, 0]);
        Assert.Equal(new Rgba32(255, 0, 0, 255), image[3, 4]);
    }

    /// <summary>
    ///     Test that every transform verb runs as a real process, gives the same file as the equivalent render
    ///     invocation, and writes one result line.
    /// </summary>
    [Fact]
    public void CanvasNetTool_TransformCommands_EachVerb_MatchesRenderEquivalent()
    {
        // Arrange: the gradient, and each verb with its operand and the render option that is the same
        using var directory = new TempDirectory();
        var input = FixtureFactory.WriteSource(directory.Path, "png");
        (string Verb, string Operand, string Option)[] cases =
        [
            ("crop", "1,1,6,4", "--crop"),
            ("resize", "6x4", "--resize"),
            ("rotate", "270", "--rotate"),
            ("flip", "v", "--flip"),
            ("pad", "2,1,0,3", "--pad")
        ];

        foreach (var (verb, operand, option) in cases)
        {
            var viaVerb = directory.Combine($"{verb}.png");
            var viaRender = directory.Combine($"{verb}-render.png");

            // Act: the verb as a real process, and render in-process
            var exitCode = Runner.Run(out var text, "dotnet", _dllPath, verb, input, operand, "-o", viaVerb);
            var render = ToolHost.Invoke("render", input, option, operand, "-o", viaRender);

            // Assert: success, one result line from the process, and the same bytes
            Assert.Equal(0, exitCode);
            Assert.Equal(0, render.ExitCode);
            Assert.StartsWith($"wrote {viaVerb} (", text.TrimEnd());
            Assert.Single(text.Split('\n', StringSplitOptions.RemoveEmptyEntries));
            Assert.Equal(File.ReadAllBytes(viaRender), File.ReadAllBytes(viaVerb));
        }
    }

    /// <summary>
    ///     Test that an invalid operation value, and a region outside the image, are concise expected errors
    ///     (exit code 1, the code in the JSON document, no stack trace) and write nothing.
    /// </summary>
    [Fact]
    public void CanvasNetTool_Pipeline_UnsupportedOrImpossibleOperations_AreReportedAsExpectedErrors()
    {
        // Arrange
        using var directory = new TempDirectory();
        var input = FixtureFactory.WriteSource(directory.Path, "png");
        var output = directory.Combine("out.png");
        (string[] Args, string Code, string Text)[] cases =
        [
            (["rotate", input, "abc"], "usage-error", "Invalid value 'abc'"),
            (["render", input, "--grid", "3"], "usage-error", "Invalid value '3' for --grid"),
            (["render", input, "--levels", "5,5"], "usage-error", "Invalid value '5,5' for --levels"),
            (["crop", input, "50,50,10,10"], "usage-error", "outside the 12x8 image"),
            (["pad", input, "9000"], "size-limit", "8192"),
            (["resize", input, "10000x10"], "size-limit", "8192")
        ];

        foreach (var (args, code, text) in cases)
        {
            // Act
            var (exitCode, stdOut, stdErr) = ToolHost.Invoke([.. args, "-o", output, "--json"]);

            // Assert: exit code 1, concise error, JSON error document, nothing written
            Assert.Equal(1, exitCode);
            Assert.StartsWith($"Error: {code}:", stdErr);
            Assert.Contains(text, stdErr);
            Assert.DoesNotContain("   at ", stdErr);
            using var document = JsonDocument.Parse(stdOut);
            Assert.False(document.RootElement.GetProperty("ok").GetBoolean());
            Assert.Equal(code, document.RootElement.GetProperty("error").GetProperty("code").GetString());
            Assert.False(File.Exists(output));
        }
    }

    /// <summary>
    ///     Test that the transform commands are listed in the help of the tool and have their own help.
    /// </summary>
    [Fact]
    public void CanvasNetTool_TransformCommands_Help_ListsVerbsAndTheirUsage()
    {
        // Act
        var top = ToolHost.Invoke("--help");
        var crop = ToolHost.Invoke("crop", "--help");

        // Assert
        Assert.Equal(0, top.ExitCode);
        foreach (var verb in new[] { "crop", "resize", "rotate", "flip", "pad" })
        {
            Assert.Contains($"  {verb}", top.StdOut);
        }

        Assert.Equal(0, crop.ExitCode);
        Assert.Contains("canvasnet crop <input> <geometry> -o <output> [options]", crop.StdOut);
        Assert.Contains("--pad-color", crop.StdOut);
    }
}
