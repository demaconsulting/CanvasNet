namespace DemaConsulting.CanvasNet.Tool.Tests;

/// <summary>
///     Unit tests for the Validation class.
/// </summary>
/// <remarks>
///     The tests that only read the outcome of a not-silent run with a TRX results file share one run through
///     <see cref="ValidationRunFixture"/>; the tests of the other options (silent, depth, silent output with a TRX
///     results file, other results formats) run the self-validation with their own context.
/// </remarks>
[Collection("Sequential")]
public class ValidationTests : IClassFixture<ValidationRunFixture>
{
    /// <summary>
    ///     The shared run of the self-validation with a TRX results file and normal output.
    /// </summary>
    private readonly ValidationRunFixture _run;

    /// <summary>
    ///     Initializes a new instance of the <see cref="ValidationTests"/> class.
    /// </summary>
    /// <param name="run">The shared self-validation run, started on first use.</param>
    public ValidationTests(ValidationRunFixture run)
    {
        _run = run;
    }

    /// <summary>
    ///     Test that Run prints the summary lines.
    /// </summary>
    [Fact]
    public void Validation_Run_NotSilent_PrintsSummary()
    {
        // Arrange: (none - the fixture's context is not silent so the summary reaches standard output)

        // Act: run the self-validation (the shared run, started on first use)
        var stdOut = _run.StdOut;

        // Assert: header, both platform self-tests, and a summary with no failures are printed
        Assert.Contains("# DEMA Consulting CanvasNet Tool", stdOut);
        Assert.Contains("CanvasNetTool_VersionDisplay - Passed", stdOut);
        Assert.Contains("CanvasNetTool_HelpDisplay - Passed", stdOut);
        Assert.Contains("CanvasNetTool_Formats - Passed", stdOut);
        Assert.Matches(@"Total Tests: \d+", stdOut);
        Assert.Matches(@"Passed: \d+", stdOut);
        Assert.Contains("Failed: 0", stdOut);
    }

    /// <summary>
    ///     Test that Run executes the formats self-test and records it in the results file.
    /// </summary>
    [Fact]
    public void Validation_Run_FormatsSelfTest_PassesAndIsRecorded()
    {
        // Arrange: the TRX path of the shared run of a context that is not silent (the fixture deletes the file)
        var resultsFile = _run.ResultsFile;

        // Act: run the self-validation (the shared run, started on first use)
        var stdOut = _run.StdOut;

        // Assert: the formats self-test passed, and its name is in the results file
        Assert.Equal(0, _run.ExitCode);
        Assert.Contains("✓ CanvasNetTool_Formats - Passed", stdOut);
        Assert.Contains("CanvasNetTool_Formats", File.ReadAllText(resultsFile));
    }

    /// <summary>
    ///     Test that Run executes the imaging self-tests and records them in the results file.
    /// </summary>
    [Fact]
    public void Validation_Run_ImagingSelfTests_PassAndAreRecorded()
    {
        // Arrange: the TRX path of the shared run of a context that is not silent (the fixture deletes the file)
        var resultsFile = _run.ResultsFile;

        // Act: run the self-validation (the shared run, started on first use)
        var stdOut = _run.StdOut;

        // Assert: each imaging self-test passed and is named in the results file
        Assert.Equal(0, _run.ExitCode);
        var content = File.ReadAllText(resultsFile);
        foreach (var name in new[]
                 {
                     "CanvasNetTool_RenderPng", "CanvasNetTool_ConvertFormats", "CanvasNetTool_Info", "CanvasNetTool_RenderSvg",
                     "CanvasNetTool_PdfMinimal", "CanvasNetTool_RenderScad", "CanvasNetTool_CropResize", "CanvasNetTool_RotateFlipPad"
                 })
        {
            Assert.Contains($"✓ {name} - Passed", stdOut);
            Assert.Contains(name, content);
        }
    }

    /// <summary>
    ///     Test that Run executes the compare and montage self-tests and records them in the results file.
    /// </summary>
    [Fact]
    public void Validation_Run_CompareMontageSelfTests_PassAndAreRecorded()
    {
        // Arrange: the TRX path of the shared run of a context that is not silent (the fixture deletes the file)
        var resultsFile = _run.ResultsFile;

        // Act: run the self-validation (the shared run, started on first use)
        var stdOut = _run.StdOut;

        // Assert: each self-test passed and is named in the results file, and twenty self-tests ran in all
        Assert.Equal(0, _run.ExitCode);
        var content = File.ReadAllText(resultsFile);
        foreach (var name in new[] { "CanvasNetTool_Compare", "CanvasNetTool_Montage" })
        {
            Assert.Contains($"✓ {name} - Passed", stdOut);
            Assert.Contains(name, content);
        }

        Assert.Contains("Total Tests: 20", stdOut);
    }

    /// <summary>
    ///     Test that Run executes the adjustments self-test and records it in the results file.
    /// </summary>
    [Fact]
    public void Validation_Run_AdjustmentsSelfTest_PassesAndIsRecorded()
    {
        // Arrange: the TRX path of the shared run of a context that is not silent (the fixture deletes the file)
        var resultsFile = _run.ResultsFile;

        // Act: run the self-validation (the shared run, started on first use)
        var stdOut = _run.StdOut;

        // Assert: the photo-operations self-test passed, is named in the results file, and no test failed
        Assert.Equal(0, _run.ExitCode);
        Assert.Contains("✓ CanvasNetTool_Adjustments - Passed", stdOut);
        Assert.Contains("CanvasNetTool_Adjustments", File.ReadAllText(resultsFile));
        Assert.Contains("Failed: 0", stdOut);
    }

    /// <summary>
    ///     Test that Run executes the Vega-Lite self-test, records it in the results file, and that twenty self-tests ran.
    /// </summary>
    [Fact]
    public void Validation_Run_VegaLiteSelfTest_PassesAndIsRecorded()
    {
        // Arrange: the TRX path of the shared run of a context that is not silent (the fixture deletes the file)
        var resultsFile = _run.ResultsFile;

        // Act: run the self-validation (the shared run, started on first use)
        var stdOut = _run.StdOut;

        // Assert: the chart self-test passed, is named in the results file, and all twenty self-tests passed
        Assert.Equal(0, _run.ExitCode);
        Assert.Contains("✓ CanvasNetTool_RenderVegaLite - Passed", stdOut);
        Assert.Contains("CanvasNetTool_RenderVegaLite", File.ReadAllText(resultsFile));
        Assert.Contains("Total Tests: 20", stdOut);
        Assert.Contains("Passed: 20", stdOut);
        Assert.Contains("Failed: 0", stdOut);
    }

    /// <summary>
    ///     Test that Run executes the Mermaid self-test and records it in the results file.
    /// </summary>
    [Fact]
    public void Validation_Run_MermaidSelfTest_PassesAndIsRecorded()
    {
        // Arrange: the TRX path of the shared run of a context that is not silent (the fixture deletes the file)
        var resultsFile = _run.ResultsFile;

        // Act: run the self-validation (the shared run, started on first use)
        var stdOut = _run.StdOut;

        // Assert: the diagram self-test passed, is named in the results file, and no test failed
        Assert.Equal(0, _run.ExitCode);
        Assert.Contains("✓ CanvasNetTool_RenderMermaid - Passed", stdOut);
        Assert.Contains("CanvasNetTool_RenderMermaid", File.ReadAllText(resultsFile));
        Assert.Contains("Failed: 0", stdOut);
    }

    /// <summary>
    ///     Test that Run executes the PlantUML self-test and records it in the results file.
    /// </summary>
    [Fact]
    public void Validation_Run_PlantUmlSelfTest_PassesAndIsRecorded()
    {
        // Arrange: the TRX path of the shared run of a context that is not silent (the fixture deletes the file)
        var resultsFile = _run.ResultsFile;

        // Act: run the self-validation (the shared run, started on first use)
        var stdOut = _run.StdOut;

        // Assert: the diagram self-test passed, is named in the results file, and no test failed
        Assert.Equal(0, _run.ExitCode);
        Assert.Contains("✓ CanvasNetTool_RenderPlantUml - Passed", stdOut);
        Assert.Contains("CanvasNetTool_RenderPlantUml", File.ReadAllText(resultsFile));
        Assert.Contains("Failed: 0", stdOut);
    }

    /// <summary>
    ///     Test that Run executes the MathML self-test and records it in the results file.
    /// </summary>
    [Fact]
    public void Validation_Run_MathMlSelfTest_PassesAndIsRecorded()
    {
        // Arrange: the TRX path of the shared run of a context that is not silent (the fixture deletes the file)
        var resultsFile = _run.ResultsFile;

        // Act: run the self-validation (the shared run, started on first use)
        var stdOut = _run.StdOut;

        // Assert: the equation self-test passed, is named in the results file, and no test failed
        Assert.Equal(0, _run.ExitCode);
        Assert.Contains("✓ CanvasNetTool_RenderMathMl - Passed", stdOut);
        Assert.Contains("CanvasNetTool_RenderMathMl", File.ReadAllText(resultsFile));
        Assert.Contains("Failed: 0", stdOut);
    }

    /// <summary>
    ///     Test that Run executes the twenty self-tests in their documented order, with the Mermaid, PlantUML, MathML, and Pandoc
    ///     filter self-tests right after the Vega-Lite one and the help-examples self-test last.
    /// </summary>
    [Fact]
    public void Validation_Run_TwentySelfTests_RunInTheDocumentedOrder()
    {
        // Arrange: (none - the fixture's context is not silent so every self-test line reaches standard output)

        // Act: run the self-validation (the shared run, started on first use)
        var stdOut = _run.StdOut;

        // Assert: the names of the passed tests, in the order they were printed
        var names = stdOut.Split('\n')
            .Select(line => line.Trim())
            .Where(line => line.StartsWith("✓ ", StringComparison.Ordinal))
            .Select(line => line[2..line.IndexOf(" - ", StringComparison.Ordinal)])
            .ToList();
        Assert.Equal(
            [
                "CanvasNetTool_VersionDisplay", "CanvasNetTool_HelpDisplay", "CanvasNetTool_Formats", "CanvasNetTool_RenderPng",
                "CanvasNetTool_ConvertFormats", "CanvasNetTool_Info", "CanvasNetTool_RenderSvg", "CanvasNetTool_PdfMinimal",
                "CanvasNetTool_RenderScad", "CanvasNetTool_RenderVegaLite", "CanvasNetTool_RenderMermaid", "CanvasNetTool_RenderPlantUml",
                "CanvasNetTool_RenderMathMl",
                "CanvasNetTool_PandocFilter", "CanvasNetTool_CropResize",
                "CanvasNetTool_RotateFlipPad", "CanvasNetTool_Compare", "CanvasNetTool_Montage", "CanvasNetTool_Adjustments",
                "CanvasNetTool_HelpExamples"
            ],
            names);
        Assert.Equal(0, _run.ExitCode);
    }

    /// <summary>
    ///     Test that Run executes the help-examples self-test and records it in the results file.
    /// </summary>
    [Fact]
    public void Validation_Run_HelpExamplesSelfTest_PassesAndIsRecorded()
    {
        // Arrange: the TRX path of the shared run of a context that is not silent (the fixture deletes the file)
        var resultsFile = _run.ResultsFile;

        // Act: run the self-validation (the shared run, started on first use)
        var stdOut = _run.StdOut;

        // Assert: the help-examples self-test passed, is named in the results file, and no test failed
        Assert.Equal(0, _run.ExitCode);
        Assert.Contains("✓ CanvasNetTool_HelpExamples - Passed", stdOut);
        Assert.Contains("CanvasNetTool_HelpExamples", File.ReadAllText(resultsFile));
        Assert.Contains("Failed: 0", stdOut);
    }

    /// <summary>
    ///     Test that Run succeeds with exit code zero.
    /// </summary>
    [Fact]
    public void Validation_Run_WithSilentContext_ExitCodeIsZero()
    {
        // Arrange: a silent context
        using var context = Context.Create(["--silent"]);

        // Act: run the self-validation
        Validation.Run(context);

        // Assert: every self-test passed
        Assert.Equal(0, context.ExitCode);
    }

    /// <summary>
    ///     Test that Run uses the requested heading depth.
    /// </summary>
    [Fact]
    public void Validation_Run_WithDepth_UsesHeadingDepth()
    {
        // Arrange: a context with heading depth 3
        using var context = Context.Create(["--depth", "3"]);

        // Act: run the self-validation
        var (stdOut, _) = ToolHost.Capture(() => Validation.Run(context));

        // Assert: the heading has three hashes
        Assert.Contains("### DEMA Consulting CanvasNet Tool", stdOut);
    }

    /// <summary>
    ///     Test that Run writes a TRX file naming the platform self-tests.
    /// </summary>
    [Fact]
    public void Validation_Run_WithTrxResultsFile_WritesTrxFile()
    {
        // Arrange: a temporary TRX path
        var resultsFile = Path.Join(Path.GetTempPath(), $"canvasnet_validation_test_{Guid.NewGuid()}.trx");

        try
        {
            using var context = Context.Create(["--silent", "--results", resultsFile]);

            // Act: run the self-validation
            Validation.Run(context);

            // Assert: the TRX file exists, is a TRX document, and records both contractual self-test names
            Assert.Equal(0, context.ExitCode);
            Assert.True(File.Exists(resultsFile));
            var content = File.ReadAllText(resultsFile);
            Assert.Contains("<TestRun", content);
            Assert.Contains("CanvasNetTool_VersionDisplay", content);
            Assert.Contains("CanvasNetTool_HelpDisplay", content);
            Assert.Contains("CanvasNetTool_Formats", content);
        }
        finally
        {
            File.Delete(resultsFile);
        }
    }

    /// <summary>
    ///     Test that Run writes a JUnit XML file.
    /// </summary>
    [Fact]
    public void Validation_Run_WithXmlResultsFile_WritesXmlFile()
    {
        // Arrange: a temporary XML path
        var resultsFile = Path.Join(Path.GetTempPath(), $"canvasnet_validation_test_{Guid.NewGuid()}.xml");

        try
        {
            using var context = Context.Create(["--silent", "--results", resultsFile]);

            // Act: run the self-validation
            Validation.Run(context);

            // Assert: the file exists and is a JUnit document
            Assert.Equal(0, context.ExitCode);
            Assert.True(File.Exists(resultsFile));
            Assert.Contains("<testsuites", File.ReadAllText(resultsFile));
        }
        finally
        {
            File.Delete(resultsFile);
        }
    }

    /// <summary>
    ///     Test that Run reports an unsupported results extension and writes no file.
    /// </summary>
    [Fact]
    public void Validation_Run_WithUnsupportedResultsFormat_DoesNotWriteFile()
    {
        // Arrange: a results path with an unsupported extension
        var resultsFile = Path.Join(Path.GetTempPath(), $"canvasnet_validation_test_{Guid.NewGuid()}.json");

        try
        {
            using var context = Context.Create(["--silent", "--results", resultsFile]);

            // Act: run the self-validation
            Validation.Run(context);

            // Assert: the error exit code is set and nothing was written
            Assert.Equal(1, context.ExitCode);
            Assert.False(File.Exists(resultsFile));
        }
        finally
        {
            File.Delete(resultsFile);
        }
    }

    /// <summary>
    ///     Test that Run creates the missing folder of the results file and writes the file into it.
    /// </summary>
    [Fact]
    public void Validation_Run_ResultsInMissingFolder_CreatesFolderAndWritesFile()
    {
        // Arrange: (none - the fixture's results file is in a folder that did not exist before the run)

        // Act: run the self-validation (the shared run, started on first use)
        var exitCode = _run.ExitCode;

        // Assert: the run passed and the results file was written into the created folder
        Assert.Equal(0, exitCode);
        Assert.True(File.Exists(_run.ResultsFile));
        Assert.Contains("<TestRun", File.ReadAllText(_run.ResultsFile));
    }

    /// <summary>
    ///     Test that every line of the information table of the header has the same width.
    /// </summary>
    [Fact]
    public void Validation_Run_HeaderTable_EveryLineHasTheSameWidth()
    {
        // Arrange: (none - the fixture's context is not silent so the header reaches standard output)

        // Act: take the table lines of the shared run's header
        var table = _run.StdOut
            .Split('\n')
            .Select(line => line.TrimEnd('\r'))
            .SkipWhile(line => !line.StartsWith("| Information", StringComparison.Ordinal))
            .TakeWhile(line => line.StartsWith('|'))
            .ToList();

        // Assert: the header, the separator, and the five rows all have the length of the header line
        Assert.Equal(7, table.Count);
        Assert.All(table, line => Assert.Equal(table[0].Length, line.Length));
        Assert.Contains(table, line => line.StartsWith("| Time Stamp ", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Test that a results file whose folder cannot be created is reported as an error with exit code 1 when the
    ///     tool runs the self-validation.
    /// </summary>
    [Fact]
    public void Validation_Run_ResultsFolderIsAFile_ReportsErrorAndExitCodeOne()
    {
        // Arrange: a results path whose folder is an existing file, and a log that receives the silent output
        using var directory = new TempDirectory();
        var blocker = directory.Combine("blocker");
        File.WriteAllText(blocker, "a file, not a folder");
        var resultsFile = Path.Join(blocker, "validation.trx");
        var log = directory.Combine("validation.log");

        // Act: run the tool's self-validation through the program
        int exitCode;
        using (var context = Context.Create(["--validate", "--silent", "--log", log, "--results", resultsFile]))
        {
            Program.Run(context);
            exitCode = context.ExitCode;
        }

        // Assert: exit code 1, the error is logged once with a single Error prefix, and no results file was written
        Assert.Equal(1, exitCode);
        var logged = File.ReadAllText(log);
        Assert.Contains("Error: Failed to write results file:", logged);
        Assert.DoesNotContain("Error: Error:", logged);
        Assert.False(File.Exists(resultsFile));
    }

    /// <summary>
    ///     Test that Run rejects a null context.
    /// </summary>
    [Fact]
    public void Validation_Run_NullContext_ThrowsArgumentNullException()
    {
        // Arrange / Act / Assert: a null context is rejected
        Assert.Throws<ArgumentNullException>(() => Validation.Run(null!));
    }

    /// <summary>
    ///     Builds a formats result document that lists the given input formats and the PNG output format.
    /// </summary>
    /// <param name="inputs">The input format names to list.</param>
    /// <param name="ok">The value of the success flag.</param>
    /// <returns>The JSON text.</returns>
    private static string FormatsDocument(IEnumerable<string> inputs, bool ok = true)
    {
        var list = string.Join(",", inputs.Select(name => $"{{\"format\":\"{name}\"}}"));
        return $"{{\"schemaVersion\":{ResultWriter.SchemaVersion},\"ok\":{(ok ? "true" : "false")},\"command\":\"formats\","
               + $"\"inputs\":[{list}],\"outputs\":[{{\"format\":\"png\"}}]}}";
    }

    /// <summary>
    ///     Test that the formats check accepts a document that lists every required input format.
    /// </summary>
    [Fact]
    public void Validation_CheckFormatsDocument_EveryRequiredInput_Passes()
    {
        // Arrange / Act: a successful document with every required input format
        var problem = Validation.CheckFormatsDocument(FormatsDocument(Validation.RequiredInputFormats));

        // Assert: nothing is reported
        Assert.Null(problem);
    }

    /// <summary>
    ///     Test that the formats check names the one required input format that the document lacks.
    /// </summary>
    /// <param name="missing">The format left out of the document.</param>
    [Theory]
    [InlineData("png")]
    [InlineData("svg")]
    [InlineData("pdf")]
    [InlineData("pptx")]
    [InlineData("vsdx")]
    [InlineData("scad")]
    [InlineData("vega-lite")]
    [InlineData("mermaid")]
    [InlineData("plantuml")]
    [InlineData("mathml")]
    public void Validation_CheckFormatsDocument_MissingInput_FailsAndNamesIt(string missing)
    {
        // Arrange: every required input format except one
        var json = FormatsDocument(Validation.RequiredInputFormats.Where(format => format != missing));

        // Act: check the document
        var problem = Validation.CheckFormatsDocument(json);

        // Assert: the check fails and names the missing format
        Assert.NotNull(problem);
        Assert.EndsWith($"input format {missing}", problem);
    }

    /// <summary>
    ///     Test that the formats check rejects a document that is not a success result.
    /// </summary>
    [Fact]
    public void Validation_CheckFormatsDocument_NotOk_Fails()
    {
        // Arrange / Act: a document that lists every input format but whose success flag is false
        var problem = Validation.CheckFormatsDocument(FormatsDocument(Validation.RequiredInputFormats, ok: false));

        // Assert: the check fails
        Assert.NotNull(problem);
    }

    /// <summary>
    ///     Test that the scaled-size check accepts sizes within the tolerance of the natural size times the scale,
    ///     including both boundaries, and rejects sizes one pixel beyond them.
    /// </summary>
    /// <param name="scaledWidth">The width of the scaled picture.</param>
    /// <param name="scaledHeight">The height of the scaled picture.</param>
    /// <param name="expected">Whether the size is accepted.</param>
    [Theory]
    [InlineData(276, 88, true)] // exactly twice a 138 x 44 picture
    [InlineData(275, 88, true)] // one pixel narrower, as a real render is
    [InlineData(272, 84, true)] // the lower boundary of both dimensions
    [InlineData(280, 92, true)] // the upper boundary of both dimensions
    [InlineData(271, 88, false)] // the width one beyond the lower boundary
    [InlineData(281, 88, false)] // the width one beyond the upper boundary
    [InlineData(276, 83, false)] // the height one beyond the lower boundary
    [InlineData(276, 93, false)] // the height one beyond the upper boundary
    [InlineData(138, 44, false)] // the unscaled size
    public void Validation_IsScaledSize_Boundaries_AreAsDocumented(int scaledWidth, int scaledHeight, bool expected)
    {
        // Arrange / Act: compare with twice the natural size of 138 x 44
        var actual = Validation.IsScaledSize(scaledWidth, scaledHeight, 138, 44, 2);

        // Assert: accepted only within the tolerance
        Assert.Equal(expected, actual);
        Assert.Equal(4, Validation.ScaledSizeTolerance);
    }
}
