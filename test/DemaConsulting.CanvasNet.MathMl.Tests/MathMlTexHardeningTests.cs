using System.Text;

namespace DemaConsulting.CanvasNet.MathMl.Tests;

/// <summary>
///     Hardening tests of the TeX front end: seeded mutation of the golden corpus and seeded random text, which may only
///     produce a document or the documented exceptions, and the limits of hostile but well-formed input.
/// </summary>
/// <remarks>
///     The tests measure results and limits, never the clock. The seeds are fixed, so a failure reproduces.
/// </remarks>
public class MathMlTexHardeningTests
{
    /// <summary>The fragments of TeX that mutation inserts.</summary>
    private static readonly string[] Fragments =
    [
        "{", "}", "^", "_", "&", "\\\\", "'", "~", "$", "%", "#", "\\", "\\left", "\\right", "\\middle", "\\left(", "\\right)", "\\begin{matrix}",
        "\\end{matrix}", "\\begin{aligned}", "\\end{aligned}", "\\begin{array}{cc}", "\\end{array}", "\\frac", "\\frac{", "\\sqrt[", "]", "\\sqrt",
        "\\sum", "\\int", "\\lim", "\\limits", "\\nolimits", "\\over", "\\choose", "\\text{", "\\text{a$", "$b$", "\\operatorname{", "\\operatorname*",
        "\\mathbf{", "\\mathbb", "\\bf", "\\displaystyle", "\\hat", "\\overbrace", "\\underbrace", "\\bigl", "\\Bigr|", "\\not", "\\substack{",
        "\\foo", "\\!", "\\hline", "\\label{", "\\nonumber", "\\xrightarrow[", "\\phantom", "\\pmod", "\\\\[3pt]", "\u00E9", "\u2211", "\uD83D\uDE00", "\uD800",
        "\u0001", "12.5", "x", "(", ")", "[", "|",
    ];

    /// <summary>
    ///     Validates that a seeded mutation fuzzer over the corpus (truncation, deletion, insertion of TeX fragments,
    ///     duplication, character flips) only ever sees the documented exceptions, each syntax error with the TeX code or the
    ///     limit code and a location in the TeX text, and that a successful render has the size of its measure and the SVG
    ///     export has the same size and baseline.
    /// </summary>
    [Fact]
    public void MathMlTexHardening_MutatedCorpus_ThrowsOnlyDocumentedExceptions()
    {
        // Arrange
        var random = new Random(20261223);
        var texts = MathMlTexTests.Corpus.Values.OrderBy(entry => entry.Name, StringComparer.Ordinal).Select(entry => entry.Tex).ToList();
        var unexpected = new List<string>();
        var parsed = 0;

        // Act
        var round = 0;
        foreach (var tex in texts)
        {
            for (var i = 0; i < 12; i++)
            {
                var text = Mutate(tex, random);
                var (problem, readable) = Exercise(text, strict: round++ % 3 == 0);
                parsed += readable ? 1 : 0;
                if (problem is not null)
                {
                    unexpected.Add($"{problem}\n--- text ---\n{text}");
                }
            }
        }

        // Assert
        Assert.True(texts.Count >= 60);
        Assert.True(parsed > texts.Count, $"only {parsed} mutated texts were readable, so the fuzzer is not reaching the renderer");
        Assert.True(unexpected.Count == 0, string.Join("\n=====\n", unexpected.Take(3)));
    }

    /// <summary>
    ///     Validates that seeded random text over the alphabet of TeX (commands, braces, scripts, separators, white space,
    ///     non-ASCII characters) only ever produces a document or the documented exceptions.
    /// </summary>
    [Fact]
    public void MathMlTexHardening_RandomText_ThrowsOnlyDocumentedExceptions()
    {
        // Arrange
        var random = new Random(20261224);
        var unexpected = new List<string>();
        var parsed = 0;

        // Act
        for (var round = 0; round < 600; round++)
        {
            // The count of fragments is drawn first, then a fragment and a separator for each, as a loop would
            var text = string.Concat(Enumerable.Range(0, random.Next(1, 6))
                .Select(_ => Fragments[random.Next(Fragments.Length)] + (random.Next(4) == 0 ? " " : string.Empty)));
            var (problem, readable) = Exercise(text, strict: round % 5 == 0);
            parsed += readable ? 1 : 0;
            if (problem is not null)
            {
                unexpected.Add($"{problem}\n--- text ---\n{text}");
            }
        }

        // Assert
        Assert.True(parsed > 50, $"only {parsed} random texts were readable");
        Assert.True(unexpected.Count == 0, string.Join("\n=====\n", unexpected.Take(3)));
    }

    /// <summary>
    ///     Validates that a table of cells at the limit parses and one beyond fails, and that a long but valid row of
    ///     scripts, accents and fractions measures under a small layout budget with the documented limit error at most.
    /// </summary>
    [Fact]
    public void MathMlTexHardening_LargeInputs_StayWithinTheLimits()
    {
        // Arrange
        var limits = new MathMlLimits { MaxTableCells = 64, MaxLayoutWork = 20_000 };
        var open = new MathMlOpenOptions { Limits = limits };
        var atLimit = "\\begin{matrix}" + string.Join("\\\\", Enumerable.Repeat(string.Join("&", Enumerable.Repeat("x", 8)), 8)) + "\\end{matrix}";
        var beyond = "\\begin{matrix}" + string.Join("\\\\", Enumerable.Repeat(string.Join("&", Enumerable.Repeat("x", 8)), 9)) + "\\end{matrix}";
        var busy = string.Concat(Enumerable.Repeat("\\hat{x}^{2}_{i}\\frac{a}{b}\\sqrt{c}", 2_000));

        // Act
        var document = MathMlDocument.ParseTex(atLimit, MathMlDisplay.Block, open);
        var cells = Assert.Throws<MathMlSyntaxException>(() => MathMlDocument.ParseTex(beyond, MathMlDisplay.Block, open));
        var render = Assert.Throws<MathMlRenderException>(() => MathMlDocument.ParseTex(busy).Measure(new MathMlRenderOptions { Limits = limits }, TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal(1 + 1 + 8 + 64 + 64, document.ElementCount);
        Assert.Equal(MathMlDiagnosticCodes.LimitExceeded, cells.Code);
        Assert.Equal(MathMlDiagnosticCodes.LimitExceeded, render.Code);
    }

    /// <summary>
    ///     Reads, measures and renders a text, in normal or strict mode, and checks the outcome against the documented
    ///     behavior.
    /// </summary>
    /// <param name="text">The TeX text.</param>
    /// <param name="strict">Whether strict mode is on.</param>
    /// <returns>A description of the problem, or null when the outcome is documented, and whether the text was read.</returns>
    private static (string? Problem, bool Parsed) Exercise(string text, bool strict)
    {
        var parsed = false;
        string? problem = null;
        var exception = Record.Exception(() =>
        {
            var document = MathMlDocument.ParseTex(text, strict ? MathMlDisplay.Block : MathMlDisplay.Inline, new MathMlOpenOptions { SourceName = "fuzz.tex" });
            parsed = true;
            var options = new MathMlRenderOptions { FontSize = 8, ThrowOnUnsupportedFeature = strict, Limits = new MathMlLimits { MaxLayoutWork = 200_000 } };
            var size = document.Measure(options, TestContext.Current.CancellationToken);
            var picture = document.RenderSvg(options, TestContext.Current.CancellationToken);
            problem = picture.Size == size && picture.Ascent + picture.Descent == picture.Height
                ? null
                : $"svg {picture.Size} differs from measure {size}";
        });

        return (exception is null ? problem : Classify(exception, strict), parsed);
    }

    /// <summary>
    ///     Checks an exception against the documented behavior.
    /// </summary>
    /// <param name="exception">The exception.</param>
    /// <param name="strict">Whether strict mode is on.</param>
    /// <returns>A description of the problem, or null when the exception is documented.</returns>
    private static string? Classify(Exception exception, bool strict) => exception switch
    {
        MathMlSyntaxException ex => ex.Location.IsKnown && ex.Location.SourceName == "fuzz.tex"
            && ex.Code is MathMlDiagnosticCodes.TexSyntaxError or MathMlDiagnosticCodes.LimitExceeded && !string.IsNullOrEmpty(ex.Hint)
                ? null
                : $"syntax error without a code, a location or a hint: {ex.Code} {ex.Message}",
        MathMlRenderException ex => ex.Code == MathMlDiagnosticCodes.LimitExceeded && ex.Location.IsKnown ? null : $"render error: {ex.Code} {ex.Message} {ex.InnerException}",
        MathMlUnsupportedFeatureException ex when strict =>
            ex.Feature == MathMlDiagnosticCodes.TexCommandUnsupported || ex.Feature.StartsWith("mathml-", StringComparison.Ordinal) ? null : $"unexpected feature {ex.Feature}",
        InvalidDataException => null,
        _ => $"undocumented {exception.GetType().Name}: {exception}",
    };

    /// <summary>
    ///     Mutates a text one to three times: truncates it, deletes a range, inserts a fragment, duplicates a range or flips
    ///     a character.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="random">The seeded generator.</param>
    /// <returns>The mutated text.</returns>
    private static string Mutate(string text, Random random)
    {
        var builder = new StringBuilder(text);
        for (var i = random.Next(1, 4); i > 0; i--)
        {
            var position = random.Next(builder.Length + 1);
            switch (random.Next(5))
            {
                case 0 when builder.Length > 0:
                    builder.Length = position;
                    break;
                case 1 when builder.Length > 0:
                    var start = Math.Min(position, builder.Length - 1);
                    builder.Remove(start, Math.Min(random.Next(1, 8), builder.Length - start));
                    break;
                case 2:
                    builder.Insert(position, Fragments[random.Next(Fragments.Length)]);
                    break;
                case 3 when builder.Length > 1:
                    var from = Math.Min(position, builder.Length - 1);
                    builder.Insert(from, builder.ToString(from, Math.Min(random.Next(1, 10), builder.Length - from)));
                    break;
                case 4 when builder.Length > 0:
                    builder[Math.Min(position, builder.Length - 1)] = (char)random.Next(32, 127);
                    break;
                default:
                    break;
            }
        }

        return builder.ToString();
    }
}
