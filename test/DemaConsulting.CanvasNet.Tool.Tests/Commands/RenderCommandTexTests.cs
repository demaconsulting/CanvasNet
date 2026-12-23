using System.Text.Json;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.Tool.Commands;

namespace DemaConsulting.CanvasNet.Tool.Tests.Commands;

/// <summary>
///     Tests of the render command (and <c>info</c>) with TeX math equations (<c>.tex</c>): the picture, the display that
///     the delimiters and the fragment choose, the SVG output, the errors with the position in the TeX file, and
///     <c>--strict</c>.
/// </summary>
[Collection("Sequential")]
public class RenderCommandTexTests
{
    /// <summary>A sum with limits: below and above the sign in block display, beside it inline.</summary>
    private const string Sum = "\\sum_{k=1}^{n} k = \\frac{n(n+1)}{2}\n";

    /// <summary>
    ///     Runs the render command with <c>--json</c> and returns the document it prints.
    /// </summary>
    /// <param name="args">The command arguments.</param>
    /// <returns>The parsed document; the caller disposes it.</returns>
    private static JsonDocument RunJson(params string[] args)
    {
        using var context = Context.Create(["--json"]);
        var command = new RenderCommand();
        var (stdOut, _) = ToolHost.Capture(() => command.Run(context, args));
        return JsonDocument.Parse(stdOut);
    }

    /// <summary>
    ///     Runs the render command and returns the error it fails with.
    /// </summary>
    /// <param name="args">The command arguments.</param>
    /// <returns>The exception.</returns>
    private static ToolException RunFailing(params string[] args)
    {
        using var context = Context.Create([]);
        var command = new RenderCommand();
        return ToolHost.ExpectFailure(() => command.Run(context, args));
    }

    /// <summary>
    ///     Counts the pixels of a picture with dark ink.
    /// </summary>
    /// <param name="surface">The picture.</param>
    /// <returns>The number of opaque pixels whose red channel is below 96.</returns>
    private static int Ink(Surface surface) =>
        Enumerable.Range(0, surface.Height).Sum(y => Enumerable.Range(0, surface.Width).Count(x => surface[x, y].A == 255 && surface[x, y].R < 96));

    /// <summary>
    ///     Test that a TeX equation is drawn strictly at the natural size a probe reports, over white with dark ink, as a
    ///     block equation, and that the result names the format and a render operation without a diagnostic.
    /// </summary>
    [Fact]
    public void RenderCommand_Run_TexEquation_DrawsAtTheNaturalSizeOverWhite()
    {
        // Arrange
        using var directory = new TempDirectory();
        var input = FixtureFactory.WriteText(directory.Path, "sum.tex", Sum);
        var output = directory.Combine("sum.png");
        var info = SourceLoader.Probe(input);

        // Act
        using var document = RunJson(input, "-o", output, "--strict");

        // Assert
        var root = document.RootElement;
        Assert.Equal("mathml", root.GetProperty("input").GetProperty("format").GetString());
        using var image = PngCodec.Load(output);
        Assert.Equal((info.Width, info.Height), (image.Width, image.Height));
        Assert.Equal(new Rgba32(255, 255, 255, 255), image[0, 0]);
        Assert.True(Ink(image) > 100);
        Assert.Equal("block", info.Equation!.Display);
        Assert.Equal("render", Assert.Single(root.GetProperty("operations").EnumerateArray()).GetProperty("op").GetString());
        Assert.Empty(root.GetProperty("diagnostics").EnumerateArray());

        // Assert: the usage text names TeX math, the fragment, and an example
        var usage = new RenderCommand().Usage;
        Assert.Contains("TeX math (.tex)", usage, StringComparison.Ordinal);
        Assert.Contains("eq.tex#display=inline", usage, StringComparison.Ordinal);
        Assert.Contains("canvasnet render euler.tex --scale 3 -o euler.png", usage, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Test that the dollar signs of the file and the <c>display=inline</c> fragment lay the sum out inline, with its
    ///     limits beside the sign, so that the picture is lower than the block one.
    /// </summary>
    [Fact]
    public void RenderCommand_Run_TexDelimitersAndFragment_ChooseTheDisplay()
    {
        // Arrange
        using var directory = new TempDirectory();
        var block = FixtureFactory.WriteText(directory.Path, "block.tex", Sum);
        var dollars = FixtureFactory.WriteText(directory.Path, "dollars.tex", "$" + Sum.Trim() + "$");

        // Act
        using var blockDocument = RunJson(block, "-o", directory.Combine("block.png"));
        using var dollarDocument = RunJson(dollars, "-o", directory.Combine("dollars.png"));
        using var fragmentDocument = RunJson(block + "#display=inline", "-o", directory.Combine("fragment.png"));

        // Assert: the same inline picture, lower than the block one
        using var blockImage = PngCodec.Load(directory.Combine("block.png"));
        using var dollarImage = PngCodec.Load(directory.Combine("dollars.png"));
        using var fragmentImage = PngCodec.Load(directory.Combine("fragment.png"));
        Assert.True(dollarImage.Height < blockImage.Height);
        Assert.Equal((dollarImage.Width, dollarImage.Height), (fragmentImage.Width, fragmentImage.Height));
        Assert.Equal("display=inline", fragmentDocument.RootElement.GetProperty("input").GetProperty("fragment").GetString());
        Assert.Equal("render", blockDocument.RootElement.GetProperty("operations")[0].GetProperty("op").GetString());
        Assert.Equal("render", dollarDocument.RootElement.GetProperty("operations")[0].GetProperty("op").GetString());
    }

    /// <summary>
    ///     Test that a TeX equation is written as SVG with <c>.svg</c> as the output name, at the size of its picture.
    /// </summary>
    [Fact]
    public void RenderCommand_Run_TexToSvg_WritesTheEquation()
    {
        // Arrange
        using var directory = new TempDirectory();
        var input = FixtureFactory.WriteText(directory.Path, "sum.tex", Sum);
        var output = directory.Combine("sum.svg");
        var info = SourceLoader.Probe(input);

        // Act
        using var document = RunJson(input, "-o", output);

        // Assert
        var text = File.ReadAllText(output);
        Assert.StartsWith("<svg", text.TrimStart(), StringComparison.Ordinal);
        Assert.Contains($"width=\"{info.Width}\"", text, StringComparison.Ordinal);
        Assert.Equal("svg", document.RootElement.GetProperty("outputs")[0].GetProperty("format").GetString());
    }

    /// <summary>
    ///     Test that malformed TeX fails with the <c>mathml-error</c> code and the position in the TeX file, that a command
    ///     that is not supported is an <c>unsupported-feature</c> error with <c>--strict</c> (and a note without), and that
    ///     <c>--theme</c> is a usage error for TeX as for MathML.
    /// </summary>
    [Fact]
    public void RenderCommand_Run_TexErrors_AreLocatedAndStrictFailsOnUnsupportedCommands()
    {
        // Arrange
        using var directory = new TempDirectory();
        var broken = FixtureFactory.WriteText(directory.Path, "broken.tex", "x +\n \\frac{a}{b");
        var color = FixtureFactory.WriteText(directory.Path, "color.tex", "x + \\color{red} y");

        // Act
        var syntax = RunFailing(broken, "-o", directory.Combine("broken.png"));
        var strict = RunFailing(color, "-o", directory.Combine("strict.png"), "--strict");
        var theme = RunFailing(color, "-o", directory.Combine("theme.png"), "--theme", "dark");
        using var lenient = RunJson(color, "-o", directory.Combine("lenient.png"));

        // Assert
        Assert.Equal(ErrorCodes.MathMlError, syntax.Code);
        Assert.Contains("broken.tex:2:", syntax.Message, StringComparison.Ordinal);
        Assert.Equal(ErrorCodes.UnsupportedFeature, strict.Code);
        Assert.False(File.Exists(directory.Combine("strict.png")));
        Assert.Equal(ErrorCodes.UsageError, theme.Code);
        var note = Assert.Single(lenient.RootElement.GetProperty("diagnostics").EnumerateArray());
        Assert.Equal("mathml-tex-command-unsupported", note.GetProperty("code").GetString());
    }
}
