namespace DemaConsulting.CanvasNet.MathMl.Tests;

/// <content>
///     The golden corpus: each equation of <c>Fixtures/tex/corpus.txt</c> is drawn from its TeX text and from the MathML
///     that is written beside it by hand, and the two drawings must be the same.
/// </content>
public partial class MathMlTexTests
{
    /// <summary>
    ///     An entry of the golden corpus.
    /// </summary>
    /// <param name="Name">The name.</param>
    /// <param name="Display">The display mode.</param>
    /// <param name="Tex">The TeX text.</param>
    /// <param name="MathMl">The content of the <c>math</c> element.</param>
    public sealed record CorpusEntry(string Name, MathMlDisplay Display, string Tex, string MathMl);

    /// <summary>The entries of the corpus by name.</summary>
    internal static readonly Dictionary<string, CorpusEntry> Corpus = LoadCorpus();

    /// <summary>
    ///     Gets the names of the corpus entries, for the theory.
    /// </summary>
    public static TheoryData<string> CorpusNames
    {
        get
        {
            var data = new TheoryData<string>();
            foreach (var name in Corpus.Keys)
            {
                data.Add(name);
            }

            return data;
        }
    }

    /// <summary>
    ///     Reads the corpus file.
    /// </summary>
    /// <returns>The entries by name.</returns>
    private static Dictionary<string, CorpusEntry> LoadCorpus()
    {
        var entries = new Dictionary<string, CorpusEntry>(StringComparer.Ordinal);
        var lines = File.ReadAllLines(Path.Join(AppContext.BaseDirectory, "Fixtures", "tex", "corpus.txt"));
        string? name = null;
        var display = MathMlDisplay.Inline;
        List<string> tex = [];
        List<string> mathMl = [];
        var inMathMl = false;

        void Finish()
        {
            if (name is not null)
            {
                entries.Add(name, new CorpusEntry(name, display, string.Join('\n', tex), string.Join('\n', mathMl)));
            }
        }

        foreach (var line in lines)
        {
            if (line.StartsWith("### ", StringComparison.Ordinal))
            {
                Finish();
                var parts = line[4..].Split('|', StringSplitOptions.TrimEntries);
                (name, display, tex, mathMl, inMathMl) = (parts[0], parts[1] == "block" ? MathMlDisplay.Block : MathMlDisplay.Inline, [], [], false);
            }
            else if (name is null || line.StartsWith('#'))
            {
                continue;
            }
            else if (line == "---")
            {
                inMathMl = true;
            }
            else if (inMathMl)
            {
                if (line.Length > 0)
                {
                    mathMl.Add(line);
                }
            }
            else
            {
                tex.Add(line);
            }
        }

        Finish();
        return entries;
    }

    /// <summary>
    ///     Validates the corpus itself: enough entries, every construct of the request, unique names.
    /// </summary>
    [Fact]
    public void MathMlTex_Corpus_CoversTheRequestedConstructs()
    {
        // Arrange
        string[] required =
        [
            "\\frac", "\\dfrac", "\\tfrac", "\\sqrt[", "^", "_", "'", "\\alpha", "\\Gamma", "\\mathrm", "\\mathbf", "\\mathit",
            "\\mathsf", "\\mathtt", "\\mathcal", "\\mathbb", "\\text", "\\operatorname", "\\sin", "\\lim", "\\max", "\\sum",
            "\\prod", "\\int", "\\oint", "\\leq", "\\to", "\\cup", "\\land", "\\cdot", "\\times", "\\pm", "\\neq", "\\approx",
            "\\infty", "\\partial", "\\nabla", "\\hat", "\\bar", "\\vec", "\\dot", "\\tilde", "\\overline", "\\underline",
            "\\overbrace", "\\underbrace", "\\left", "\\right", "\\middle", "\\bigl", "pmatrix", "bmatrix", "vmatrix", "cases",
            "aligned", "array", "\\,", "\\;", "\\quad", "\\qquad", "\\{", "\\%", "\\&", "\\#", "\\_",
        ];
        var all = string.Join('\n', Corpus.Values.Select(entry => entry.Tex));

        // Act
        var missing = required.Where(construct => !all.Contains(construct, StringComparison.Ordinal)).ToList();

        // Assert
        Assert.True(Corpus.Count >= 60, $"the corpus has {Corpus.Count} entries");
        Assert.Empty(missing);
    }

    /// <summary>
    ///     Validates that every equation of the corpus is drawn from its TeX text exactly as the MathML written by hand is
    ///     drawn: the same SVG text, the same size and baseline, the same raster size, and no report in strict mode.
    /// </summary>
    /// <param name="name">The name of the entry.</param>
    [Theory]
    [MemberData(nameof(CorpusNames))]
    public void MathMlTex_Corpus_DrawsTheSameAsHandWrittenMathMl(string name)
    {
        // Arrange
        var entry = Corpus[name];
        var attributes = entry.Display == MathMlDisplay.Block ? "display=\"block\"" : "display=\"inline\"";
        var fromTex = MathMlDocument.ParseTex(entry.Tex, entry.Display);
        var fromMathMl = MathMlDocument.Parse(MathMlTestHelpers.Math(entry.MathMl, attributes));
        var (texOptions, texWarnings, texUnsupported) = MathMlTestHelpers.Collecting(strict: true, fontSize: 20);
        var (mathMlOptions, mathMlWarnings, _) = MathMlTestHelpers.Collecting(strict: true, fontSize: 20);

        // Act
        var texPicture = fromTex.RenderSvg(texOptions, TestContext.Current.CancellationToken);
        var mathMlPicture = fromMathMl.RenderSvg(mathMlOptions, TestContext.Current.CancellationToken);
        using var texSurface = fromTex.Render(texOptions, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(mathMlPicture.ToSvgText(), texPicture.ToSvgText());
        Assert.Equal(mathMlPicture.Size, texPicture.Size);
        Assert.Equal((texPicture.Width, texPicture.Height), (texSurface.Width, texSurface.Height));
        Assert.Equal(fromMathMl.Display, fromTex.Display);
        Assert.Equal(mathMlWarnings, texWarnings);
        Assert.Empty(texWarnings);
        Assert.Empty(texUnsupported);
        Assert.True(texPicture.Width >= 1 && texPicture.Height >= 1);
    }
}
