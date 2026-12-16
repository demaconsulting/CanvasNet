using DemaConsulting.CanvasNet.Tool.Commands;
using static DemaConsulting.CanvasNet.Tool.Tests.JsonShape;
using static DemaConsulting.CanvasNet.Tool.Tests.ToolJsonShapes;

namespace DemaConsulting.CanvasNet.Tool.Tests;

/// <summary>
///     System-level tests that pin the shape of the documents of <c>canvasnet help ... --json</c>: the envelope with the
///     command <c>help</c>, the <c>kind</c> of the document, and the fields of each kind.
/// </summary>
public partial class CanvasNetToolTests
{
    /// <summary>
    ///     Test that each help invocation that writes a document of one kind writes the pinned shape of that kind.
    /// </summary>
    /// <param name="kind">The <c>kind</c> the document must have.</param>
    /// <param name="commandLine">The command line, with the arguments separated by spaces, without <c>--json</c>.</param>
    [Theory]
    [InlineData("index", "help")]
    [InlineData("index", "--help")]
    [InlineData("index", "help help")]
    [InlineData("index", "help --all")]
    [InlineData("command", "help render")]
    [InlineData("command", "render --help")]
    [InlineData("command", "help compare")]
    [InlineData("topics", "help topics")]
    [InlineData("card", "help scad")]
    [InlineData("card", "help scad anchors")]
    [InlineData("card", "help mermaid gantt")]
    [InlineData("card", "help json")]
    [InlineData("card", "help json results")]
    [InlineData("card", "help json diagnostics")]
    [InlineData("card", "help json help")]
    [InlineData("card", "help errors")]
    [InlineData("examples", "help scad --examples")]
    [InlineData("examples", "help scad anchors --examples")]
    [InlineData("example", "help scad anchors --example anchors")]
    [InlineData("search", "help --search gantt")]
    [InlineData("cards", "help --tag svg")]
    public void CanvasNetTool_JsonShape_HelpDocument_HasThePinnedShapeOfItsKind(string kind, string commandLine)
    {
        // Arrange: the shape of the kind
        var shape = kind switch
        {
            "index" => HelpIndex,
            "command" => HelpCommand,
            "topics" => HelpTopicList,
            "card" => HelpCard,
            "examples" => HelpExamples,
            "example" => HelpExampleDocument,
            "search" => HelpSearch,
            _ => HelpCardList
        };

        // Act: run the help command in process
        var (exitCode, stdOut, _) = ToolHost.Invoke([.. commandLine.Split(' '), "--json"]);
        using var document = ParseSingleDocument(stdOut);

        // Assert: the envelope of the help command, the kind, and the fields of the kind
        Assert.Equal(0, exitCode);
        Success("help", shape).AssertMatches(document.RootElement, $"{commandLine} ({kind})");
        Assert.Equal(kind, document.RootElement.GetProperty("kind").GetString());
    }

    /// <summary>
    ///     Test that the help of every command, by <c>help &lt;command&gt;</c> and by <c>&lt;command&gt; --help</c>, is
    ///     the <c>command</c> document of that command and lists its options.
    /// </summary>
    /// <param name="command">The canonical name of the command.</param>
    [Theory]
    [MemberData(nameof(CommandNames))]
    public void CanvasNetTool_JsonShape_HelpOfEveryCommand_IsACommandDocument(string command)
    {
        // Arrange / Act: ask for the help of the command in both forms
        var (helpExit, byHelp, _) = ToolHost.Invoke("help", command, "--json");
        var (flagExit, byFlag, _) = ToolHost.Invoke(command, "--help", "--json");
        using var helpDocument = ParseSingleDocument(byHelp);
        using var flagDocument = ParseSingleDocument(byFlag);

        // Assert: both are the same command document of the command
        Assert.Equal(0, helpExit);
        Assert.Equal(0, flagExit);
        Success("help", HelpCommand).AssertMatches(helpDocument.RootElement, $"help {command}");
        Success("help", HelpCommand).AssertMatches(flagDocument.RootElement, $"{command} --help");
        Assert.Equal(command, helpDocument.RootElement.GetProperty("topic").GetString());
        Assert.Equal(byHelp, byFlag);
    }

    /// <summary>
    ///     Test that the index document lists every command of the tool, and that the topics document lists the cards the
    ///     index names as its topics.
    /// </summary>
    [Fact]
    public void CanvasNetTool_JsonShape_HelpIndex_ListsEveryCommand()
    {
        // Arrange / Act
        var (_, stdOut, _) = ToolHost.Invoke("help", "--json");
        using var document = ParseSingleDocument(stdOut);

        // Assert: the commands of the index are the commands of the registry, and the help topics are listed
        var listed = document.RootElement.GetProperty("commands").EnumerateArray().Select(c => c.GetProperty("name").GetString()).ToArray();
        Assert.Equal(CommandRegistry.CreateDefault().Commands.Select(c => c.Name), listed);
        Assert.NotEmpty(document.RootElement.GetProperty("topics").EnumerateArray());
        Assert.NotEmpty(document.RootElement.GetProperty("globalOptions").EnumerateArray());
    }

    /// <summary>
    ///     Test that a help failure, an unknown subject, card, example, tag, or option, is a failure document of the help
    ///     command with the code <c>usage-error</c>, a hint, and exit code 1.
    /// </summary>
    /// <param name="commandLine">The command line, with the arguments separated by spaces, without <c>--json</c>.</param>
    [Theory]
    [InlineData("help nothing")]
    [InlineData("help scad nothing")]
    [InlineData("help scad --example nothing")]
    [InlineData("help --tag nothing")]
    [InlineData("help --search")]
    [InlineData("help --no-such-option")]
    public void CanvasNetTool_JsonShape_HelpFailure_IsAUsageErrorDocument(string commandLine)
    {
        // Arrange / Act: run a help command that cannot be answered
        var (exitCode, stdOut, _) = ToolHost.Invoke([.. commandLine.Split(' '), "--json"]);
        using var document = ParseSingleDocument(stdOut);

        // Assert: the failure document of help, without a kind
        Assert.Equal(1, exitCode);
        Failure("help").AssertMatches(document.RootElement, $"{commandLine} failure");
        Assert.Equal("usage-error", document.RootElement.GetProperty("error").GetProperty("code").GetString());
        Assert.False(document.RootElement.TryGetProperty("kind", out _));
    }
}
