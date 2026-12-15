using DemaConsulting.CanvasNet.Svg.Model;
using DemaConsulting.CanvasNet.Svg.Serialization;

namespace DemaConsulting.CanvasNet.Svg.Tests.Serialization;

/// <summary>
///     Shared helpers of the typed-model tests: loading documents from text and fixture files, and finding
///     nodes of a type in a loaded tree.
/// </summary>
internal static class SvgModelTestSupport
{
    /// <summary>The wrapper that gives an inline document its root element.</summary>
    private const string RootStart = "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"100\" height=\"100\">";

    /// <summary>Gets the directory of the SVG fixture corpus, copied next to the test assembly.</summary>
    public static string FixtureDirectory => Path.Join(AppContext.BaseDirectory, "SvgFixtures");

    /// <summary>Loads an inline document body inside a standard root element.</summary>
    /// <param name="body">The markup placed inside the root <c>svg</c>.</param>
    /// <returns>The loaded document.</returns>
    public static SvgDocument LoadBody(string body) => SvgReader.Read(RootStart + body + "</svg>");

    /// <summary>Loads a fixture file by name.</summary>
    /// <param name="fileName">The file name inside the fixture directory.</param>
    /// <returns>The loaded document.</returns>
    public static SvgDocument LoadFixture(string fileName)
    {
        using var stream = File.OpenRead(Path.Join(FixtureDirectory, fileName));
        return SvgReader.Read(stream);
    }

    /// <summary>Lists the fixture SVG files.</summary>
    /// <returns>The file names, in a stable order.</returns>
    public static IEnumerable<string> FixtureNames() =>
        Directory.GetFiles(FixtureDirectory, "*.svg").Select(f => Path.GetFileName(f)).Order(StringComparer.Ordinal);

    /// <summary>Writes a document and reads the text back.</summary>
    /// <param name="document">The document.</param>
    /// <returns>The reloaded document.</returns>
    public static SvgDocument RoundTrip(SvgDocument document) => SvgReader.Read(SvgWriter.WriteToString(document));

    /// <summary>Finds the first node of a type anywhere below a node, itself included.</summary>
    /// <typeparam name="T">The node type.</typeparam>
    /// <param name="node">The node to search from.</param>
    /// <returns>The first match in document order, or <see langword="null"/>.</returns>
    public static T? First<T>(SvgNode node)
        where T : SvgNode => All<T>(node).FirstOrDefault();

    /// <summary>Finds every node of a type anywhere below a node, itself included.</summary>
    /// <typeparam name="T">The node type.</typeparam>
    /// <param name="node">The node to search from.</param>
    /// <returns>The matches in document order.</returns>
    public static IEnumerable<T> All<T>(SvgNode node)
        where T : SvgNode
    {
        if (node is T match)
        {
            yield return match;
        }

        foreach (var child in node.GetChildren())
        {
            foreach (var nested in All<T>(child))
            {
                yield return nested;
            }
        }
    }
}
