using System.Text;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.Svg;
using DemaConsulting.CanvasNet.Viewer.Imaging;

namespace DemaConsulting.CanvasNet.Viewer.Tests.Imaging;

/// <summary>
///     Tests that the style of the drawing around a picture does not change a picture spliced into it: the style sheets of
///     the drawing (type, class, id and universal selectors) and the properties inherited from the groups around the
///     <c>image</c> element.
/// </summary>
public sealed class SvgFlattenerVectorIsolationTests
{
    /// <summary>
    ///     The style sheet of a hostile drawing: rules for the elements, classes and ids pictures are made of.
    /// </summary>
    private const string HostileStyle =
        "<style>text{fill:red;font-family:serif;font-size:30px} path{stroke:blue;stroke-width:5} rect{fill:lime;opacity:.4} "
        + ".node{fill:yellow;stroke:red} .mermaid-node{fill:orange} g{fill:fuchsia;stroke-linecap:round} *{stroke-linejoin:bevel} "
        + "tspan{fill:red;font:italic bold 30px serif} #flow{fill:red} #page{fill:red}</style>";

    /// <summary>
    ///     A picture of the drawing's own kind of content, as a linked SVG: a class a rule of the drawing names, and text
    ///     that sets no font.
    /// </summary>
    private const string LinkedSvg =
        "<svg xmlns='http://www.w3.org/2000/svg' width='120' height='60'><rect class='node' x='4' y='4' width='60' height='40' "
        + "fill='green'/><text x='8' y='30' fill='navy' font-size='14'>Hi</text><path d='M70 10 L110 50' stroke-width='2' stroke='black'/></svg>";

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
            Assert.Contains("<style", hostileSvg, StringComparison.Ordinal);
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

        // Assert: no element carries the class a rule of the drawing names
        Assert.DoesNotContain("class=\"node\"", svg, StringComparison.Ordinal);
        Assert.Contains("node\"", svg, StringComparison.Ordinal);
        Assert.Contains("class=\"", svg, StringComparison.Ordinal);
    }
}
