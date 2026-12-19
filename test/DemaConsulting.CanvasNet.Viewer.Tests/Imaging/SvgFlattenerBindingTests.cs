using System.Globalization;
using DemaConsulting.CanvasNet.Positions;
using DemaConsulting.CanvasNet.Svg;
using DemaConsulting.CanvasNet.Svg.Model;
using DemaConsulting.CanvasNet.Svg.Serialization;
using DemaConsulting.CanvasNet.Viewer.Imaging;

namespace DemaConsulting.CanvasNet.Viewer.Tests.Imaging;

/// <summary>
///     Unit tests for the position bindings of the SvgFlattener unit: the numbers of a resolved binding are baked from the
///     captured picture (its size and the positions recorded when it was drawn) and its <c>cn:</c> attribute is removed
///     from the model of the copy; a binding that is not resolved keeps its attribute and numbers and is a warning.
/// </summary>
public class SvgFlattenerBindingTests
{
    /// <summary>A flowchart with two nodes.</summary>
    private const string Flowchart = "flowchart LR\n    A[Start] --> B[End]\n";

    /// <summary>
    ///     Writes a 400 by 200 drawing whose image <c>pic</c> places <c>flow.mmd</c> at 20,30 in a 300 by 120 box.
    /// </summary>
    /// <param name="directory">The folder.</param>
    /// <param name="body">The markup after the image.</param>
    /// <param name="prefix">The prefix of the CanvasNet namespace.</param>
    /// <returns>The path and the text of the drawing.</returns>
    private static (string Path, string Text) WriteDrawing(TempDirectory directory, string body, string prefix = "cn")
    {
        FixtureFactory.WriteText(directory.Path, "flow.mmd", Flowchart);
        var text = $"<svg xmlns='http://www.w3.org/2000/svg' xmlns:{prefix}='https://demaconsulting.com/canvasnet' width='400' height='200' viewBox='0 0 400 200'>\n"
                   + "  <image id='pic' href='flow.mmd' x='20' y='30' width='300' height='120'/>\n"
                   + $"  {body}\n</svg>\n";
        return (FixtureFactory.WriteText(directory.Path, "figure.svg", text), text);
    }

    /// <summary>
    ///     Computes, independently of the flattener, where a node of the diagram lands in the copy: the diagram is drawn
    ///     alone at the size of the picture of the copy, and its pixel is fitted into the 300 by 120 placement at 20,30 the
    ///     way an SVG reader fits the picture (<c>xMidYMid meet</c>).
    /// </summary>
    /// <param name="directory">The folder of the diagram.</param>
    /// <param name="picture">The picture the flatten reported.</param>
    /// <param name="node">The node id.</param>
    /// <returns>The expected coordinates, formatted as the copy writes them.</returns>
    private static (string X, string Y) Expected(TempDirectory directory, FlattenedImage picture, string node)
    {
        using var alone = SourceLoader.Load(
            directory.Combine("flow.mmd"),
            new SourceOptions { Width = picture.Width, Height = picture.Height, Positions = PositionSelection.Parse(["node:" + node]) });
        var pixel = Assert.Single(alone.Positions).Pixel!.Value;
        var scale = Math.Min(300.0 / picture.Width, 120.0 / picture.Height);
        var x = 20 + ((300 - (picture.Width * scale)) / 2) + (pixel.X * scale);
        var y = 30 + ((120 - (picture.Height * scale)) / 2) + (pixel.Y * scale);
        static string Format(double value) => Math.Round(value, 3, MidpointRounding.AwayFromZero).ToString("0.###", CultureInfo.InvariantCulture);
        return (Format(x), Format(y));
    }

    /// <summary>
    ///     Flattens a drawing next to it.
    /// </summary>
    /// <param name="directory">The folder.</param>
    /// <param name="path">The drawing.</param>
    /// <param name="strict"><see langword="true"/> for the strict policy.</param>
    /// <returns>The result.</returns>
    private static FlattenResult Flatten(TempDirectory directory, string path, bool strict = false)
    {
        return SvgFlattener.Execute(SourceLoader.Probe(path), new FlattenRequest(directory.Combine("flat.svg")) { Strict = strict });
    }

    /// <summary>
    ///     Test that a resolved binding writes the numbers of the picture into the existing coordinates, removes its
    ///     attribute and the namespace declaration, counts as a change, and keeps every other byte; the diagram itself is
    ///     spliced as vector, and the positions are those of the pixels of the same diagram.
    /// </summary>
    /// <param name="prefix">The prefix of the CanvasNet namespace.</param>
    [Theory]
    [InlineData("cn")]
    [InlineData("q")]
    public void SvgFlattener_Execute_ResolvedBinding_IsBaked(string prefix)
    {
        // Arrange
        using var directory = new TempDirectory();
        var (path, text) = WriteDrawing(directory, $"<line x1='0' y1='0' x2='1' y2='1' {prefix}:x2y2='#pic node:B'/>", prefix);

        // Act
        var result = Flatten(directory, path);
        var copy = File.ReadAllText(directory.Combine("flat.svg"));

        // Assert: the copy is the drawing with the image replaced by its picture, and the line with the two numbers and
        // without the binding and the declaration
        var picture = Assert.Single(result.Replaced);
        var (x, y) = Expected(directory, picture, "B");
        var document = SvgReader.Read(copy);
        var children = document.Root.Children;
        Assert.Equal("pic", Assert.IsType<SvgGroup>(children[0]).Id);
        var line = Assert.IsType<SvgLine>(children[1]);
        Assert.Equal((x, y), (line.X2.Value.ToString("0.###", CultureInfo.InvariantCulture), line.Y2.Value.ToString("0.###", CultureInfo.InvariantCulture)));
        Assert.Equal((0f, 0f), (line.X1.Value, line.Y1.Value));
        Assert.Null(document.Notes.BindingOf(line));
        Assert.DoesNotContain("flow.mmd", copy, StringComparison.Ordinal);
        Assert.DoesNotContain(prefix + ":", copy, StringComparison.Ordinal);
        Assert.Equal(SvgFlattener.VectorMode, picture.Mode);
        Assert.True(result.Flattened);
        Assert.Equal((1, 0), (result.ResolvedBindings, result.UnresolvedBindings));
        Assert.Empty(result.Diagnostics);
        Assert.NotEqual(text, copy);
    }

    /// <summary>
    ///     Test that coordinates the element does not have are inserted where the binding was, with its quote.
    /// </summary>
    [Fact]
    public void SvgFlattener_Execute_MissingCoordinates_AreInserted()
    {
        // Arrange
        using var directory = new TempDirectory();
        var (path, _) = WriteDrawing(directory, "<circle r='2' cn:center='#pic node:A'/>");

        // Act
        var result = Flatten(directory, path);
        var copy = File.ReadAllText(directory.Combine("flat.svg"));

        // Assert
        var (x, y) = Expected(directory, Assert.Single(result.Replaced), "A");
        var circle = Assert.IsType<SvgCircle>(SvgReader.Read(copy).Root.Children[^1]);
        Assert.Equal((x, y, 2f), (circle.Cx.Value.ToString("0.###", CultureInfo.InvariantCulture), circle.Cy.Value.ToString("0.###", CultureInfo.InvariantCulture), circle.R.Value));
        Assert.Equal(1, result.ResolvedBindings);
    }

    /// <summary>
    ///     Test that a binding that is not resolved keeps its attribute, its numbers and the declaration, and is a warning,
    ///     while the other binding is baked.
    /// </summary>
    [Fact]
    public void SvgFlattener_Execute_UnresolvedBinding_IsKeptAndWarned()
    {
        // Arrange
        using var directory = new TempDirectory();
        var (path, _) = WriteDrawing(directory, "<line x1='0' y1='0' x2='1' y2='1' cn:x2y2='#pic node:Zed'/><circle r='2' cn:center='#pic node:A'/>");

        // Act
        var result = Flatten(directory, path);
        var copy = File.ReadAllText(directory.Combine("flat.svg"));

        // Assert: the unresolved binding is kept with its numbers, and the namespace stays declared for it
        Assert.Contains("xmlns:cn=\"https://demaconsulting.com/canvasnet\"", copy, StringComparison.Ordinal);
        Assert.Contains("x2=\"1\" y2=\"1\" cn:x2y2=\"#pic node:Zed\"", copy, StringComparison.Ordinal);
        Assert.DoesNotContain("cn:center", copy, StringComparison.Ordinal);
        Assert.Equal((1, 1), (result.ResolvedBindings, result.UnresolvedBindings));
        Assert.Equal(SvgPositionBinding.UnmatchedCode, Assert.Single(result.Diagnostics).Code);
    }

    /// <summary>
    ///     Test that a binding that is not resolved fails a strict flatten before anything is written.
    /// </summary>
    [Fact]
    public void SvgFlattener_Execute_StrictUnresolvedBinding_WritesNothing()
    {
        // Arrange
        using var directory = new TempDirectory();
        var (path, _) = WriteDrawing(directory, "<line x1='0' y1='0' x2='1' y2='1' cn:x2y2='#pic node:Zed'/>");

        // Act
        var error = Assert.Throws<ViewerException>(() => Flatten(directory, path, strict: true));

        // Assert
        Assert.Equal(ErrorCodes.SvgBindingFailed, error.Code);
        Assert.False(File.Exists(directory.Combine("flat.svg")));
    }

    /// <summary>
    ///     Test that a binding to an image that is not painted (scaled to nothing) is unresolved and its picture is not
    ///     captured: nothing is drawn or replaced, the binding is <c>svg-binding-unavailable</c>, and no copy is written.
    /// </summary>
    [Fact]
    public void SvgFlattener_Execute_BindingToUnpaintedImage_IsNotCaptured()
    {
        // Arrange
        using var directory = new TempDirectory();
        FixtureFactory.WriteText(directory.Path, "flow.mmd", Flowchart);
        var path = FixtureFactory.WriteText(
            directory.Path,
            "figure.svg",
            "<svg xmlns='http://www.w3.org/2000/svg' xmlns:cn='https://demaconsulting.com/canvasnet' width='400' height='200' viewBox='0 0 400 200'>"
            + "<g transform='scale(0)'><image id='pic' href='flow.mmd' x='20' y='30' width='300' height='120'/></g>"
            + "<line x1='0' y1='0' x2='1' y2='1' cn:x2y2='#pic node:A'/></svg>");

        // Act
        var result = Flatten(directory, path);

        // Assert
        Assert.False(result.Flattened);
        Assert.Empty(result.Replaced);
        Assert.Equal((0, 1), (result.ResolvedBindings, result.UnresolvedBindings));
        Assert.Contains(result.Diagnostics, d => d.Code == SvgPositionBinding.UnavailableCode);
        Assert.False(File.Exists(directory.Combine("flat.svg")));
    }

    /// <summary>
    ///     Test that a binding to an image that a <c>use</c> draws again is unsupported: the fallback is kept and warned.
    /// </summary>
    [Fact]
    public void SvgFlattener_Execute_BindingToUsedImage_IsKept()
    {
        // Arrange
        using var directory = new TempDirectory();
        var (path, _) = WriteDrawing(directory, "<use href='#pic' x='5'/><line x1='0' y1='0' x2='1' y2='1' cn:x2y2='#pic node:A'/>");

        // Act
        var result = Flatten(directory, path);
        var copy = File.ReadAllText(directory.Combine("flat.svg"));

        // Assert
        Assert.Contains("cn:x2y2=\"#pic node:A\"", copy, StringComparison.Ordinal);
        Assert.Equal((0, 1), (result.ResolvedBindings, result.UnresolvedBindings));
        Assert.Equal(SvgPositionBinding.UnsupportedCode, Assert.Single(result.Diagnostics).Code);
    }
}
