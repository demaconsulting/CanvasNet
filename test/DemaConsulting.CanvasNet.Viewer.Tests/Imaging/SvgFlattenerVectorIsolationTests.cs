using System.Text;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.Svg;
using DemaConsulting.CanvasNet.Viewer.Imaging;

namespace DemaConsulting.CanvasNet.Viewer.Tests.Imaging;

/// <summary>
///     Tests that the style of the drawing around a picture does not change a picture spliced into it: the style sheets of
///     the drawing (type, class, id and universal selectors; the copy has no style sheet, only the values the model resolved
///     onto the elements) and the properties inherited from the groups around the <c>image</c> element (the group of the
///     picture states them again).
/// </summary>
public sealed class SvgFlattenerVectorIsolationTests
{
    /// <summary>
    ///     The style sheet of a hostile drawing: rules for the elements, classes and ids pictures are made of.
    /// </summary>
    private const string HostileStyle =
        "<style>text{fill:red;font-family:serif;font-size:30px} path{stroke:blue;stroke-width:5} rect{fill:lime;opacity:.4} "
        + ".node{fill:yellow;stroke:red} .mermaid-node{fill:orange} g{fill:fuchsia;stroke-linecap:round} *{stroke-linejoin:bevel} "
        + "tspan{fill:red;font:italic bold 30px serif} #flow{fill:red} #page{fill:red} "
        + "stop{stop-color:red;stop-opacity:.2} marker,pattern,clipPath,defs,symbol{fill:red;stroke:blue;stroke-width:4} "
        + "feFlood{flood-color:red;flood-opacity:.1} "
        + "text,tspan,path,circle,line,polygon,use{visibility:hidden;paint-order:stroke;color:red;text-decoration:underline;"
        + "mix-blend-mode:multiply;dominant-baseline:hanging;display:block;shape-rendering:crispEdges;text-rendering:optimizeSpeed;"
        + "letter-spacing:5px;word-spacing:9px;font-weight:bold;text-anchor:end;clip-path:url(#nothing);mask:url(#nothing)}</style>";

    /// <summary>
    ///     A picture of the drawing's own kind of content, as a linked SVG: a class a rule of the drawing names, text that
    ///     sets no font, and a gradient, a marker, a pattern, a clip path, and a <c>use</c> of a shape.
    /// </summary>
    private const string LinkedSvg =
        "<svg xmlns='http://www.w3.org/2000/svg' width='120' height='60' viewBox='0 0 120 60'>"
        + "<defs><linearGradient id='g'><stop offset='0' stop-color='green'/><stop offset='1' stop-color='navy'/></linearGradient>"
        + "<marker id='m' markerWidth='6' markerHeight='6' refX='3' refY='3' markerUnits='userSpaceOnUse'><path d='M0 0 L6 3 L0 6 Z' fill='black'/></marker>"
        + "<pattern id='p' width='4' height='4' patternUnits='userSpaceOnUse'><rect width='2' height='2' fill='gray'/></pattern>"
        + "<clipPath id='c'><rect x='0' y='0' width='100' height='50'/></clipPath>"
        + "<g id='dot'><circle cx='5' cy='5' r='4'/></g></defs>"
        + "<rect class='node' x='4' y='4' width='60' height='40' fill='url(#g)' clip-path='url(#c)'/>"
        + "<rect x='70' y='4' width='40' height='20' fill='url(#p)'/>"
        + "<text x='8' y='30' fill='navy' font-size='14'>Hi</text>"
        + "<path d='M70 50 L110 30' stroke-width='2' stroke='black' marker-end='url(#m)'/>"
        + "<use href='#dot' x='80' y='30' fill='maroon'/></svg>";

    /// <summary>
    ///     Draws an SVG text with the bundled fonts only, so the comparison does not depend on the fonts of the machine.
    /// </summary>
    /// <param name="svg">The SVG text.</param>
    /// <returns>The picture.</returns>
    private static Surface Draw(string svg)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(svg));
        return SvgCodec.Load(stream, 400, 300, null, new SvgLoadOptions { UseSystemFonts = false });
    }

    /// <summary>
    ///     Counts the pixels of two pictures that are not the same.
    /// </summary>
    /// <param name="a">The first picture.</param>
    /// <param name="b">The second picture.</param>
    /// <returns>The number of pixels that differ.</returns>
    private static int Differences(Surface a, Surface b)
    {
        var count = 0;
        for (var y = 0; y < a.Height; y++)
        {
            for (var x = 0; x < a.Width; x++)
            {
                if (!a[x, y].Equals(b[x, y]))
                {
                    count++;
                }
            }
        }

        return count;
    }

    /// <summary>
    ///     Flattens a drawing that links a picture and draws the result.
    /// </summary>
    /// <param name="directory">The folder that holds the picture.</param>
    /// <param name="picture">The name of the picture.</param>
    /// <param name="head">What goes before the picture: a style sheet, or nothing.</param>
    /// <param name="open">The group that holds the picture, or nothing.</param>
    /// <param name="close">The end of the group.</param>
    /// <param name="name">The name of the drawing.</param>
    /// <returns>The flattened text and the picture it draws.</returns>
    private static (string Svg, Surface Drawn) Flatten(string directory, string picture, string head, string open, string close, string name)
    {
        var input = FixtureFactory.WriteText(
            directory,
            name,
            "<svg xmlns='http://www.w3.org/2000/svg' xmlns:xlink='http://www.w3.org/1999/xlink' width='400' height='300' viewBox='0 0 400 300'>"
            + head + "<rect width='400' height='300' style='fill:#ffffff;opacity:1;stroke:none' id='page'/>"
            + $"{open}<image id='flow' href='{picture}' x='10' y='10' width='380' height='280'/>{close}</svg>");
        var output = Path.Combine(directory, "flat-" + name);
        SvgFlattener.Execute(SourceLoader.Probe(input), new FlattenRequest(output) { SelfContained = true });
        var svg = File.ReadAllText(output);
        return (svg, Draw(svg));
    }

    /// <summary>
    ///     Test that style rules of the drawing, and properties inherited from the groups around the image, leave a spliced
    ///     picture exactly as it is without them.
    /// </summary>
    /// <param name="fixture">The picture: a fixture below the fixtures folder, or <c>linked.svg</c>.</param>
    [Theory]
    [InlineData("mermaid/flow.mmd")]
    [InlineData("plantuml/sequence.puml")]
    [InlineData("mathml/quadratic.mml")]
    [InlineData("baskets.vl.json")]
    [InlineData("linked.svg")]
    public void SvgFlattener_Execute_HostStyle_DoesNotChangeASplicedPicture(string fixture)
    {
        // Arrange: the picture beside two drawings, a plain one and one with style sheets and inherited properties
        using var directory = new TempDirectory();
        var name = Path.GetFileName(fixture);
        if (fixture == "linked.svg")
        {
            File.WriteAllText(directory.Combine(name), LinkedSvg);
        }
        else
        {
            File.Copy(FixtureFactory.FixturePath(fixture), directory.Combine(name));
        }

        // Act
        var (plainSvg, plain) = Flatten(directory.Path, name, string.Empty, "<g>", "</g>", "plain.svg");
        var (hostileSvg, hostile) = Flatten(
            directory.Path,
            name,
            HostileStyle,
            "<g fill='red' stroke='blue' stroke-width='9' font-family='serif' font-size='40' font-weight='bold' text-anchor='end'>",
            "</g>",
            "hostile.svg");

        // Assert: both are vector, and the pictures are the same pixel by pixel
        using (plain)
        using (hostile)
        {
            Assert.DoesNotContain("data:image/png", plainSvg, StringComparison.Ordinal);
            Assert.DoesNotContain("data:image/png", hostileSvg, StringComparison.Ordinal);
            Assert.DoesNotContain("<style", hostileSvg, StringComparison.Ordinal);
            Assert.Equal(0, Differences(plain, hostile));
        }
    }

    /// <summary>
    ///     Test that the classes of a spliced picture are renamed, so a class selector of the drawing cannot match them.
    /// </summary>
    [Fact]
    public void SvgFlattener_Execute_VectorSplice_RenamesTheClassesOfThePicture()
    {
        // Arrange
        using var directory = new TempDirectory();
        File.WriteAllText(directory.Combine("linked.svg"), LinkedSvg);

        // Act
        var (svg, drawn) = Flatten(directory.Path, "linked.svg", HostileStyle, string.Empty, string.Empty, "host.svg");
        drawn.Dispose();

        // Assert: no element carries the class a rule of the drawing names, and the class of the picture has the prefix
        Assert.DoesNotContain("class=\"node\"", svg, StringComparison.Ordinal);
        Assert.Contains("class=\"cnv1-node\"", svg, StringComparison.Ordinal);
    }
}
