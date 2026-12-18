using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using DemaConsulting.CanvasNet.Svg.Model;
using DemaConsulting.CanvasNet.Svg.Serialization;
using DemaConsulting.CanvasNet.Viewer.Imaging;

namespace DemaConsulting.CanvasNet.Viewer.Tests.Imaging;

/// <summary>
///     Unit tests for what the SvgFlattener unit does because it works on the typed SVG model: what the model carries
///     round-trips as standard SVG, what it does not carry is dropped with a warning (an error with the strict policy), the
///     copy stays a drawing the SVG reader accepts, and no XML tree is edited.
/// </summary>
public class SvgFlattenerModelTests
{
    /// <summary>A drawing that uses most of what the model carries, besides the <c>image</c> that is changed.</summary>
    private const string Standard =
        "<svg xmlns='http://www.w3.org/2000/svg' xmlns:xlink='http://www.w3.org/1999/xlink' viewBox='0 0 200 100' width='200' height='100'>"
        + "<title>Board</title><desc>A board</desc>"
        + "<defs><linearGradient id='lg' x1='0' x2='1'><stop offset='0' stop-color='#fd0'/><stop offset='1' stop-color='#d0f' stop-opacity='.5'/></linearGradient>"
        + "<radialGradient id='rg' href='#lg' r='.7'/>"
        + "<pattern id='pt' width='20' height='20' patternUnits='userSpaceOnUse'><circle cx='5' cy='5' r='4' fill='#999'/></pattern>"
        + "<clipPath id='cp'><circle cx='150' cy='40' r='30'/></clipPath><mask id='mk'><rect width='200' height='100' fill='#fff' fill-opacity='.8'/></mask>"
        + "<marker id='mr' markerWidth='6' markerHeight='6' refX='3' refY='3'><circle cx='3' cy='3' r='2' fill='green'/></marker>"
        + "<filter id='fl'><feGaussianBlur stdDeviation='1.5'/></filter>"
        + "<symbol id='sy' viewBox='0 0 10 10'><rect width='10' height='10' fill='teal'/></symbol></defs>"
        + "<rect width='200' height='100' fill='url(#lg)'/><rect width='200' height='100' fill='url(#pt)' opacity='.5'/>"
        + "<g clip-path='url(#cp)' mask='url(#mk)'><rect x='100' width='100' height='100' fill='url(#rg)' filter='url(#fl)'/></g>"
        + "<path d='M10 10 L90 90 Q 120 10 150 90' stroke='black' stroke-width='2' fill='none' stroke-dasharray='4 2' marker-end='url(#mr)'/>"
        + "<use href='#sy' x='10' y='50' width='30' height='30'/>"
        + "<text x='10' y='20' font-size='16' font-family='serif' font-weight='bold'><tspan fill='red' dy='2'>Hi</tspan> there</text>"
        + "<svg x='150' y='50' width='40' height='40' viewBox='0 0 10 10'><rect width='10' height='10' fill='#0cc'/></svg>"
        + "<image href='logo.png' x='60' y='60' width='30' height='30' preserveAspectRatio='defer xMinYMin slice'/></svg>";

    /// <summary>
    ///     Writes a small PNG file that is one solid color.
    /// </summary>
    /// <param name="path">The path of the file.</param>
    private static void WritePng(string path)
    {
        using var surface = new DemaConsulting.CanvasNet.Canvas.Surface(4, 4);
        surface.Clear(new DemaConsulting.CanvasNet.Canvas.Rgba32(0, 128, 0, 255));
        DemaConsulting.CanvasNet.Codecs.PngCodec.Save(surface, path);
    }

    /// <summary>
    ///     Test that what the model carries is standard SVG that survives a flatten: the copy reads back to the model of the
    ///     drawing, with only the link of the image changed (here embedded, because the copy is self-contained).
    /// </summary>
    [Fact]
    public void SvgFlattener_Execute_StandardContent_RoundTripsThroughTheModel()
    {
        // Arrange: a drawing with gradients, a pattern, a clip path, a mask, a marker, a filter, a symbol, text, a nested svg,
        // and a link to a PNG file that the self-contained copy embeds
        using var directory = new TempDirectory();
        WritePng(directory.Combine("logo.png"));
        var input = FixtureFactory.WriteText(directory.Path, "a.svg", Standard);
        var output = directory.Combine("b.svg");

        // Act
        var result = SvgFlattener.Execute(SourceLoader.Probe(input), new FlattenRequest(output) { SelfContained = true });

        // Assert: the same model, with the link of the image embedded and its aspect with the defer keyword kept
        var copy = SvgReader.Read(File.ReadAllText(output));
        var uri = "data:image/png;base64," + Convert.ToBase64String(File.ReadAllBytes(directory.Combine("logo.png")));
        var expected = SvgReader.Read(Standard.Replace("'logo.png'", $"'{uri}'", StringComparison.Ordinal));
        Assert.Equal(expected.Root, copy.Root);
        Assert.Equal("logo.png", Assert.Single(result.Inlined).Href);
        Assert.Empty(result.Diagnostics);
        Assert.Empty(copy.Diagnostics.Items);
        var image = Assert.IsType<SvgImage>(copy.Root.Children[^1]);
        Assert.True(image.DeferAspect);
        Assert.Equal(new SvgAspectRatio(SvgAlign.XMinYMin, true), image.AspectRatio);
    }

    /// <summary>
    ///     Test that what the model does not carry is dropped from the copy and reported as a warning with its line: an
    ///     editor's private elements (an Inkscape named view), <c>metadata</c>, a script, a <c>foreignObject</c>, and an
    ///     element of another namespace; while the title, the description, and the resolved style sheet stay.
    /// </summary>
    [Fact]
    public void SvgFlattener_Execute_ContentTheModelDoesNotCarry_IsDroppedWithWarnings()
    {
        // Arrange
        using var directory = new TempDirectory();
        WritePng(directory.Combine("logo.png"));
        var input = FixtureFactory.WriteText(
            directory.Path,
            "a.svg",
            "<svg xmlns='http://www.w3.org/2000/svg' xmlns:xlink='http://www.w3.org/1999/xlink' xmlns:inkscape='http://www.inkscape.org/namespaces/inkscape'\n"
            + "     xmlns:sodipodi='http://sodipodi.sourceforge.net/DTD/sodipodi-0.dtd' viewBox='0 0 100 100' width='100' height='100'>\n"
            + "  <sodipodi:namedview id='base' inkscape:zoom='2'/>\n"
            + "  <metadata><rdf>x</rdf></metadata>\n"
            + "  <title>T</title><desc>D</desc>\n"
            + "  <style>.a{fill:green}</style><script>alert(1)</script>\n"
            + "  <foreignObject width='5' height='5'><p xmlns='http://www.w3.org/1999/xhtml'>x</p></foreignObject>\n"
            + "  <rect class='a' width='9' height='9' inkscape:label='Layer' sodipodi:nodetypes='cc'/>\n"
            + "  <image xlink:href='logo.png' width='20' height='20'/></svg>");
        var output = directory.Combine("b.svg");

        // Act
        var result = SvgFlattener.Execute(SourceLoader.Probe(input), new FlattenRequest(output) { SelfContained = true });

        // Assert: the content is gone, the notes are warnings with the line, and the standard content stays
        var text = File.ReadAllText(output);
        Assert.DoesNotContain("sodipodi", text, StringComparison.Ordinal);
        Assert.DoesNotContain("inkscape", text, StringComparison.Ordinal);
        Assert.DoesNotContain("metadata", text, StringComparison.Ordinal);
        Assert.DoesNotContain("script", text, StringComparison.Ordinal);
        Assert.DoesNotContain("foreignObject", text, StringComparison.Ordinal);
        Assert.DoesNotContain("<style", text, StringComparison.Ordinal);
        Assert.Contains("<title>T</title>", text, StringComparison.Ordinal);
        Assert.Contains("<desc>D</desc>", text, StringComparison.Ordinal);
        Assert.Contains("fill=\"#008000\"", text, StringComparison.Ordinal);
        Assert.Equal(
            [("svg-foreign-namespace", 3), ("svg-unsupported-element", 4), ("svg-unsupported-element", 6), ("svg-unsupported-element", 7), ("svg-dropped-attributes", 8), ("svg-dropped-attributes", 8)],
            result.Diagnostics.Select(d => (d.Code, d.Location?.Line ?? 0)).OrderBy(d => d.Item2));
        Assert.All(result.Diagnostics, d => Assert.Equal(("warning", "svg"), (d.Severity, d.Source)));
        Assert.Empty(SvgReader.Read(text).Diagnostics.Items);
    }

    /// <summary>
    ///     Test that attributes the model does not carry are not lost silently: one warning for each namespace (all its
    ///     elements together) and for each kind of element that lost attributes of no namespace, each with the count, some
    ///     names, and the first line; none for the namespace declarations, for the version information of the root, or for the
    ///     attributes of an element that is dropped as a whole; and none of them is written to the copy.
    /// </summary>
    [Fact]
    public void SvgFlattener_Execute_AttributesTheModelDoesNotCarry_AreReportedPerNamespaceAndElement()
    {
        // Arrange: Inkscape attributes on four elements, a private namespace, unknown attributes on a group, two rectangles and a
        // path, the root's version information, an element that is dropped with its attributes, and the declarations
        using var directory = new TempDirectory();
        WritePng(directory.Combine("logo.png"));
        var input = FixtureFactory.WriteText(
            directory.Path,
            "a.svg",
            "<svg xmlns='http://www.w3.org/2000/svg' xmlns:xlink='http://www.w3.org/1999/xlink' xmlns:inkscape='http://www.inkscape.org/namespaces/inkscape'\n"
            + "     xmlns:x='urn:x' version='1.1' baseProfile='full' viewBox='0 0 100 100' width='100' height='100' inkscape:version='1.3' x:a='1'>\n"
            + "  <metadata inkscape:foo='1' other='2'/>\n"
            + "  <g inkscape:groupmode='layer' inkscape:label='L' data-id='7'>\n"
            + "    <rect width='9' height='9' inkscape:label='R' unknown='1'/><rect width='9' height='9' data-id='8' unknown='2'/>\n"
            + "    <path d='M0 0L9 9' inkscape:connector-curvature='0' data-id='9'/>\n"
            + "  </g>\n"
            + "  <image xlink:href='logo.png' width='20' height='20'/></svg>");
        var output = directory.Combine("b.svg");

        // Act
        var result = SvgFlattener.Execute(SourceLoader.Probe(input), new FlattenRequest(output) { SelfContained = true });

        // Assert: one warning for each group in document order with the first line, after the one for the metadata element
        Assert.Equal(
            [
                ("svg-unsupported-element", 3, "Dropped element <metadata>, which the model does not represent."),
                ("svg-dropped-attributes", 1, "dropped 5 attributes in namespace http://www.inkscape.org/namespaces/inkscape (version, groupmode, label, connector-curvature)"),
                ("svg-dropped-attributes", 1, "dropped 1 attribute in namespace urn:x (a)"),
                ("svg-dropped-attributes", 4, "dropped 1 attribute on <g> (data-id)"),
                ("svg-dropped-attributes", 5, "dropped 3 attributes on <rect> (unknown, data-id)"),
                ("svg-dropped-attributes", 6, "dropped 1 attribute on <path> (data-id)"),
            ],
            result.Diagnostics.Select(d => (d.Code, d.Location?.Line ?? 0, d.Message)));
        Assert.All(result.Diagnostics, d => Assert.Equal("warning", d.Severity));
        var text = File.ReadAllText(output);
        Assert.DoesNotContain("data-id", text, StringComparison.Ordinal);
        Assert.DoesNotContain("inkscape", text, StringComparison.Ordinal);
        Assert.DoesNotContain("baseProfile", text, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Test that attributes the model does not carry are an error with the strict policy, also when nothing else is dropped
    ///     and when the drawing is a linked SVG file, and that a drawing with only declarations and the version information of
    ///     its root has no note.
    /// </summary>
    [Fact]
    public void SvgFlattener_Execute_AttributesTheModelDoesNotCarry_StrictIsAnError()
    {
        // Arrange
        using var directory = new TempDirectory();
        WritePng(directory.Combine("logo.png"));
        var clean = FixtureFactory.WriteText(
            directory.Path,
            "clean.svg",
            "<svg xmlns='http://www.w3.org/2000/svg' xmlns:xlink='http://www.w3.org/1999/xlink' xmlns:i='urn:i' version='1.1' viewBox='0 0 100 100'><image xlink:href='logo.png' width='20' height='20'/></svg>");
        var lost = FixtureFactory.WriteText(
            directory.Path,
            "lost.svg",
            "<svg xmlns='http://www.w3.org/2000/svg' xmlns:xlink='http://www.w3.org/1999/xlink' xmlns:i='urn:i' viewBox='0 0 100 100'><rect width='5' height='5' i:note='x'/><image xlink:href='logo.png' width='20' height='20'/></svg>");
        var nested = FixtureFactory.WriteText(
            directory.Path,
            "outer.svg",
            "<svg xmlns='http://www.w3.org/2000/svg' xmlns:xlink='http://www.w3.org/1999/xlink' viewBox='0 0 100 100'><image xlink:href='lost.svg' width='50' height='50'/></svg>");

        // Act
        var quiet = SvgFlattener.Execute(SourceLoader.Probe(clean), new FlattenRequest(directory.Combine("c.svg")) { Strict = true, SelfContained = true });
        var error = Assert.Throws<ViewerException>(() => SvgFlattener.Execute(SourceLoader.Probe(lost), new FlattenRequest(directory.Combine("l.svg")) { Strict = true, SelfContained = true }));
        var inner = SvgFlattener.Execute(SourceLoader.Probe(nested), new FlattenRequest(directory.Combine("o.svg")) { SelfContained = true });

        // Assert: no note for the declarations and the version; an error naming the namespace; a warning about the nested file with its origin
        Assert.Empty(quiet.Diagnostics);
        Assert.Equal(ErrorCodes.UnsupportedFeature, error.Code);
        Assert.Contains("urn:i", error.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(directory.Combine("l.svg")));
        var note = Assert.Single(inner.Diagnostics, d => d.Code == "svg-dropped-attributes");
        Assert.Contains("urn:i", note.Message, StringComparison.Ordinal);
        Assert.Equal("warning", note.Severity);
    }
    /// <summary>
    ///     Test that under the strict policy the content the model drops is an error and nothing is written.
    /// </summary>
    [Fact]
    public void SvgFlattener_Execute_ContentTheModelDoesNotCarry_StrictIsAnError()
    {
        // Arrange
        using var directory = new TempDirectory();
        WritePng(directory.Combine("logo.png"));
        var input = FixtureFactory.WriteText(
            directory.Path,
            "a.svg",
            "<svg xmlns='http://www.w3.org/2000/svg' xmlns:xlink='http://www.w3.org/1999/xlink' viewBox='0 0 100 100'><metadata/><image xlink:href='logo.png' width='20' height='20'/></svg>");
        var output = directory.Combine("out", "b.svg");

        // Act
        var error = Assert.Throws<ViewerException>(() => SvgFlattener.Execute(SourceLoader.Probe(input), new FlattenRequest(output) { Strict = true, SelfContained = true }));

        // Assert
        Assert.Equal(ErrorCodes.UnsupportedFeature, error.Code);
        Assert.Contains("metadata", error.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(output));
    }

    /// <summary>
    ///     Test that a drawing whose copy would be deeper than the SVG reader accepts keeps its picture as a PNG picture
    ///     with a warning, so the copy can be read again.
    /// </summary>
    [Fact]
    public void SvgFlattener_Execute_PictureThatWouldMakeTheCopyTooDeep_FallsBackToPng()
    {
        // Arrange: an image at depth 98 of a drawing, and a diagram that is deeper than the two levels that are left
        using var directory = new TempDirectory();
        File.Copy(FixtureFactory.FixturePath("mermaid/flow.mmd"), directory.Combine("flow.mmd"));
        var input = FixtureFactory.WriteText(
            directory.Path,
            "a.svg",
            "<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 100 100' width='100' height='100'>"
            + string.Concat(Enumerable.Repeat("<g>", 96)) + "<image href='flow.mmd' width='80' height='60'/>" + string.Concat(Enumerable.Repeat("</g>", 96))
            + "</svg>");
        var output = directory.Combine("b.svg");

        // Act
        var result = SvgFlattener.Execute(SourceLoader.Probe(input), new FlattenRequest(output));

        // Assert: a PNG picture and the reason, and the copy reads back
        Assert.Equal(SvgFlattener.RasterMode, Assert.Single(result.Replaced).Mode);
        Assert.Contains(result.Diagnostics, d => d.Code == SvgFlattener.VectorFallbackCode && d.Message.Contains("levels deep", StringComparison.Ordinal));
        Assert.Empty(SvgReader.Read(File.ReadAllText(output)).Diagnostics.Items);
    }

    /// <summary>
    ///     Test that flattening the same drawing twice writes identical bytes: the model and its writer are deterministic.
    /// </summary>
    [Fact]
    public void SvgFlattener_Execute_TwoRuns_WriteIdenticalBytes()
    {
        // Arrange
        using var directory = new TempDirectory();
        File.Copy(FixtureFactory.FixturePath("mermaid/flow.mmd"), directory.Combine("flow.mmd"));
        var input = FixtureFactory.WriteText(
            directory.Path,
            "a.svg",
            "<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 100 100' width='100' height='100'><image href='flow.mmd' width='80' height='60'/></svg>");

        // Act
        SvgFlattener.Execute(SourceLoader.Probe(input), new FlattenRequest(directory.Combine("1.svg")));
        SvgFlattener.Execute(SourceLoader.Probe(input), new FlattenRequest(directory.Combine("2.svg")));

        // Assert
        Assert.Equal(File.ReadAllBytes(directory.Combine("1.svg")), File.ReadAllBytes(directory.Combine("2.svg")));
    }

    /// <summary>
    ///     Test that the viewer does not edit an XML tree: its assembly refers to none of the types an XML document is
    ///     edited with (the <c>XElement</c> family of LINQ to XML, the DOM, and the XML readers and writers), so reading,
    ///     composing, rendering, and writing a drawing all go through the one typed SVG model.
    /// </summary>
    [Fact]
    public void ViewerAssembly_ReferencesNoXmlTreeOrXmlReaderWriter()
    {
        // Arrange: every type the assembly refers to, from its metadata
        using var stream = File.OpenRead(typeof(SvgFlattener).Assembly.Location);
        using var pe = new PEReader(stream);
        var metadata = pe.GetMetadataReader();
        var references = metadata.TypeReferences
            .Select(handle => metadata.GetTypeReference(handle))
            .Select(reference => (Namespace: metadata.GetString(reference.Namespace), Name: metadata.GetString(reference.Name)))
            .Where(reference => reference.Namespace.StartsWith("System.Xml", StringComparison.Ordinal))
            .Select(reference => reference.Namespace + "." + reference.Name)
            .ToList();

        // Act / Assert: only the exception of a malformed document is left
        Assert.DoesNotContain(references, reference => reference != "System.Xml.XmlException");
    }
}
