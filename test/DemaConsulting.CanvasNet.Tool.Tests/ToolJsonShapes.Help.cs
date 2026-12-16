using static DemaConsulting.CanvasNet.Tool.Tests.JsonShape;

namespace DemaConsulting.CanvasNet.Tool.Tests;

/// <summary>
///     The shapes of the documents of <c>canvasnet help ... --json</c>: the envelope with <c>command</c> <c>help</c>, a
///     <c>kind</c>, and the fields of that kind.
/// </summary>
internal static partial class ToolJsonShapes
{
    /// <summary>
    ///     The shape of an option of a command or of the tool, in <c>options</c> and <c>globalOptions</c>.
    /// </summary>
    private static readonly JsonShape HelpOption = ObjectOf(
        [("name", Str), ("aliases", ArrayOf(Str)), ("takesValue", Bool), ("description", Str)],
        [("valueName", NullOr(Str))]);

    /// <summary>
    ///     The shape of an entry of <c>commands</c> and of <c>topics</c> of the index document.
    /// </summary>
    private static readonly JsonShape HelpListed = ObjectOf(("name", Str), ("aliases", ArrayOf(Str)), ("summary", Str));

    /// <summary>
    ///     The shape of a reference to a card: a child or a See also entry.
    /// </summary>
    private static readonly JsonShape HelpCardReference = ObjectOf(("id", Str), ("summary", Str), ("command", Str));

    /// <summary>
    ///     The shape of an example of a card.
    /// </summary>
    private static readonly JsonShape HelpExample = ObjectOf(
        [("name", Str), ("kind", Str), ("language", Str), ("description", Str), ("content", Str)],
        [("fileName", Str), ("card", Str)]);

    /// <summary>
    ///     The shape of the <c>index</c> document of <c>canvasnet help</c>.
    /// </summary>
    public static readonly JsonShape HelpIndex = ObjectOf(
        ("kind", OneOf("index")),
        ("usage", Str),
        ("commands", ArrayOf(HelpListed)),
        ("topics", ArrayOf(HelpListed)),
        ("globalOptions", ArrayOf(HelpOption)));

    /// <summary>
    ///     The shape of the <c>command</c> document of <c>canvasnet help &lt;command&gt;</c>.
    /// </summary>
    public static readonly JsonShape HelpCommand = ObjectOf(
        ("kind", OneOf("command")),
        ("topic", Str),
        ("aliases", ArrayOf(Str)),
        ("summary", Str),
        ("usage", Str),
        ("options", ArrayOf(HelpOption)),
        ("globalOptions", ArrayOf(HelpOption)));

    /// <summary>
    ///     The shape of the <c>topics</c> document of <c>canvasnet help topics</c>.
    /// </summary>
    public static readonly JsonShape HelpTopicList = ObjectOf(
        ("kind", OneOf("topics")),
        (
            "cards",
            ArrayOf(ObjectOf(("id", Str), ("summary", Str), ("aliases", ArrayOf(Str)), ("tags", ArrayOf(Str)), ("command", Str)))
        ));

    /// <summary>
    ///     The shape of the <c>card</c> document of <c>canvasnet help &lt;topic&gt; [&lt;card&gt; ...]</c>.
    /// </summary>
    public static readonly JsonShape HelpCard = ObjectOf(
        ("kind", OneOf("card")),
        ("id", Str),
        ("title", Str),
        ("summary", Str),
        ("aliases", ArrayOf(Str)),
        ("tags", ArrayOf(Str)),
        ("body", Str),
        ("children", ArrayOf(HelpCardReference)),
        ("seeAlso", ArrayOf(HelpCardReference)),
        ("examples", ArrayOf(HelpExample)));

    /// <summary>
    ///     The shape of the <c>examples</c> document of <c>canvasnet help &lt;card&gt; --examples</c>.
    /// </summary>
    public static readonly JsonShape HelpExamples = ObjectOf(
        ("kind", OneOf("examples")),
        ("id", Str),
        ("examples", ArrayOf(HelpExample)),
        (
            "cards",
            ArrayOf(ObjectOf(("id", Str), ("summary", Str), ("command", Str), ("examples", ArrayOf(Str))))
        ));

    /// <summary>
    ///     The shape of the <c>example</c> document of <c>canvasnet help &lt;card&gt; --example &lt;name&gt;</c>.
    /// </summary>
    public static readonly JsonShape HelpExampleDocument = ObjectOf(
        ("kind", OneOf("example")),
        ("id", Str),
        ("example", HelpExample));

    /// <summary>
    ///     The shape of the <c>search</c> document of <c>canvasnet help --search &lt;text&gt;</c>.
    /// </summary>
    public static readonly JsonShape HelpSearch = ObjectOf(
        ("kind", OneOf("search")),
        ("query", Str),
        (
            "results",
            ArrayOf(ObjectOf(
                ("id", Str),
                ("title", Str),
                ("summary", Str),
                ("source", Str),
                ("score", Num),
                ("matchedOn", ArrayOf(Str)),
                ("command", Str)))
        ));

    /// <summary>
    ///     The shape of the <c>cards</c> document of <c>canvasnet help --tag &lt;tag&gt;</c>.
    /// </summary>
    public static readonly JsonShape HelpCardList = ObjectOf(
        ("kind", OneOf("cards")),
        ("filter", ObjectOf(("tags", ArrayOf(Str)), ("sources", ArrayOf(Str)))),
        (
            "cards",
            ArrayOf(ObjectOf(("id", Str), ("title", Str), ("summary", Str), ("tags", ArrayOf(Str)), ("source", Str), ("command", Str)))
        ));
}
