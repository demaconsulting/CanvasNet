using static DemaConsulting.CanvasNet.Tool.Tests.JsonShape;
using static DemaConsulting.CanvasNet.Tool.Tests.ToolJsonShapes;

namespace DemaConsulting.CanvasNet.Tool.Tests;

/// <summary>
///     System-level tests that pin the documents of the invocations that name no command: <c>--version --json</c> and
///     <c>--json</c> alone.
/// </summary>
public partial class CanvasNetToolTests
{
    /// <summary>
    ///     Test that <c>--version --json</c> (and <c>-v --json</c>) writes the <c>version</c> document with the version that
    ///     <c>--version</c> prints, exits with 0, and writes nothing else.
    /// </summary>
    /// <param name="flag">The version option.</param>
    [Theory]
    [InlineData("--version")]
    [InlineData("-v")]
    public void CanvasNetTool_JsonShape_Version_IsAVersionDocument(string flag)
    {
        // Arrange / Act: run the text form and the JSON form
        var (textExit, text, _) = ToolHost.Invoke(flag);
        var (exitCode, stdOut, stdErr) = ToolHost.Invoke(flag, "--json");
        using var document = ParseSingleDocument(stdOut);

        // Assert: the same exit code as the text form, a document with the version of the text form, and no other output
        Assert.Equal(textExit, exitCode);
        Assert.Equal(0, exitCode);
        Assert.Equal(string.Empty, stdErr);
        Success("version", VersionDocument).AssertMatches(document.RootElement, $"{flag} --json");
        var tool = document.RootElement.GetProperty("tool");
        Assert.Equal("canvasnet", tool.GetProperty("name").GetString());
        Assert.Equal(text.Trim(), tool.GetProperty("version").GetString());
        Assert.Equal(Program.Version, tool.GetProperty("version").GetString());
    }

    /// <summary>
    ///     Test that <c>--version --json --silent</c> still writes the document, because a JSON document is data.
    /// </summary>
    [Fact]
    public void CanvasNetTool_JsonShape_VersionSilent_StillWritesTheDocument()
    {
        // Arrange / Act
        var (exitCode, stdOut, stdErr) = ToolHost.Invoke("--version", "--json", "--silent");
        using var document = ParseSingleDocument(stdOut);

        // Assert
        Assert.Equal(0, exitCode);
        Assert.Equal(string.Empty, stdErr);
        Success("version", VersionDocument).AssertMatches(document.RootElement, "--version --json --silent");
    }

    /// <summary>
    ///     Test that <c>--json</c> with no command writes the help index document, with the exit code of the same command
    ///     line without <c>--json</c>, and no banner.
    /// </summary>
    [Fact]
    public void CanvasNetTool_JsonShape_NoCommand_IsTheHelpIndexDocument()
    {
        // Arrange / Act: run the text form and the JSON form
        var (textExit, _, _) = ToolHost.Invoke();
        var (exitCode, stdOut, stdErr) = ToolHost.Invoke("--json");
        using var document = ParseSingleDocument(stdOut);

        // Assert: the same exit code as the text form, and the index of the help command as the only output
        Assert.Equal(textExit, exitCode);
        Assert.Equal(0, exitCode);
        Assert.Equal(string.Empty, stdErr);
        Success("help", HelpIndex).AssertMatches(document.RootElement, "--json");
        Assert.Equal("index", document.RootElement.GetProperty("kind").GetString());
        Assert.NotEmpty(document.RootElement.GetProperty("commands").EnumerateArray());
    }

    /// <summary>
    ///     Test that the text output of <c>--version</c> and of no command is unchanged by the JSON support.
    /// </summary>
    [Fact]
    public void CanvasNetTool_JsonShape_WithoutJson_VersionAndNoCommandStayText()
    {
        // Arrange / Act
        var (versionExit, version, _) = ToolHost.Invoke("--version");
        var (noCommandExit, noCommand, _) = ToolHost.Invoke();

        // Assert: the bare version, and the banner with the usage line
        Assert.Equal(0, versionExit);
        Assert.Equal(Program.Version, version.Trim());
        Assert.Equal(0, noCommandExit);
        Assert.Contains("CanvasNet Tool version", noCommand);
        Assert.Contains("Usage: canvasnet <command> [options] (try --help)", noCommand);
    }

    /// <summary>
    ///     Runs <c>--version --json</c> and <c>--json</c> alone and asserts their documents, so that the shapes they match
    ///     are exercised.
    /// </summary>
    private static void RunVersionAndNoCommandDocuments()
    {
        // Arrange / Act
        var (_, version, _) = ToolHost.Invoke("--version", "--json");
        var (_, noCommand, _) = ToolHost.Invoke("--json");
        using var versionDocument = ParseSingleDocument(version);
        using var noCommandDocument = ParseSingleDocument(noCommand);

        // Assert
        Success("version", VersionDocument).AssertMatches(versionDocument.RootElement, "--version --json");
        Success("help", HelpIndex).AssertMatches(noCommandDocument.RootElement, "--json");
    }
}
