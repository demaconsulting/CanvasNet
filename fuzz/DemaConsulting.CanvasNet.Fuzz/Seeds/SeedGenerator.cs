using System.Text;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;

namespace DemaConsulting.CanvasNet.Fuzz.Seeds;

/// <summary>
///     Regenerates the starting seeds of the fuzz corpora from the tiny valid files of the repository's test data
///     (and, for BMP, from the codec itself, because the repository has no BMP file).
/// </summary>
/// <remarks>
///     Seeds are the files of <c>fuzz/corpus/{target}/{name}.seed</c>. The seeds named <c>regression-*</c> (the
///     minimized inputs of fixed findings) and any other file are never touched. Nothing is downloaded: every
///     source file is already committed under <c>test</c>, <c>docs</c>, or <c>src</c>.
/// </remarks>
internal static class SeedGenerator
{
    /// <summary>The selector byte that the <c>office</c> target reads as a PowerPoint presentation.</summary>
    private const byte PptxSelector = 0;

    /// <summary>The selector byte that the <c>office</c> target reads as a Visio drawing.</summary>
    private const byte VsdxSelector = 1;

    /// <summary>The seeds that are copies of repository files: the target, the seed name, and the source path.</summary>
    private static readonly (string Target, string Name, string Source, byte? Prefix)[] Copies =
    [
        .. Png("basn0g02", "basn3p01", "basn4a08", "basn2c16", "basn6a08", "basi3p01", "basi6a08", "basn0g16",
            "cdhn2c08", "ch1n3p04", "f04n0g08", "g04n2c08", "s05i3p02", "oi2n2c16", "tm3n3p02", "z03n2c08",
            "xdtn0g01", "xc1n0g08"),
        .. Jpeg("grayscale_baseline", "cmyk_baseline", "baseline_422", "baseline_420", "baseline_444", "cmyk_progressive",
            "progressive_420"),
        .. Gif("sample-green-200x200", "sample-animated-100x75", "sample-red-400x300"),
        .. Tiff("rgb_deflate", "gray_lzw", "rgb_lzw", "rgba_lzw", "gray_none", "rgb_packbits"),
        ("codecs", "jp2-lossy-q30", "test/DemaConsulting.CanvasNet.Tests/Jpeg2000Fixtures/lossy_q30.jp2", null),
        ("codecs", "jp2-gray", "test/DemaConsulting.CanvasNet.Tests/Jpeg2000Fixtures/gray.jp2", null),
        ("codecs", "jp2-alpha", "test/DemaConsulting.CanvasNet.Tests/Jpeg2000Fixtures/alpha.jp2", null),
        ("codecs", "jp2-layers3", "test/DemaConsulting.CanvasNet.Tests/Jpeg2000Fixtures/layers3.jp2", null),
        ("codecs", "j2k-lossless-raw", "test/DemaConsulting.CanvasNet.Tests/Jpeg2000Fixtures/lossless_raw.j2k", null),
        .. Svg("test/DemaConsulting.CanvasNet.Svg.Tests/SvgFixtures", "arrow-markers", "gradient", "groups-and-transforms",
            "label-halo", "shapes", "text", "tolerant-unsupported", "use-reference", "vega-px-font-size"),
        ("svg", "swatch", "docs/user_guide/examples/swatch.svg", null),
        ("svg", "release-card", "docs/user_guide/examples/embedding/release-card.svg", null),
        ("svg", "help-arrows", "src/DemaConsulting.CanvasNet.Viewer/Help/Cards/svg/arrows.svg", null),
        ("svg", "help-report", "src/DemaConsulting.CanvasNet.Viewer/Help/Cards/svg/report.svg", null),
        ("svg", "help-diagram", "src/DemaConsulting.CanvasNet.Viewer/Help/Cards/svg/diagram.svg", null),
        ("svg", "help-group", "src/DemaConsulting.CanvasNet.Viewer/Help/Cards/svg/group.svg", null),
        .. Pptx("pythonpptx-sld-blank", "pythonpptx-shp-groupshape", "pythonpptx-tbl-cell", "pythonpptx-ph-inherit-props",
            "pythonpptx-dml-line", "pythonpptx-shp-connector-props", "pythonpptx-chart-line"),
        .. Vsdx("davehoward-test5-master", "davehoward-test1", "davehoward-test9-rect-and-line", "davehoward-test4-connectors",
            "davehoward-test10-nested-shapes"),
        ("office", "vsdx-hero-drawing", "docs/images/hero/drawing.vsdx", VsdxSelector),
        ("fonts", "open-sans-regular", "test/DemaConsulting.CanvasNet.Tests/FontFixtures/OpenSans-Regular.ttf", null),
        ("fonts", "source-sans3-regular-otf", "test/DemaConsulting.CanvasNet.Tests/FontFixtures/SourceSans3-Regular.otf", null),
        .. Pdf("classic-xref-single-page", "color-rgb-rectangle-fill", "color-separation-devicen", "color-spaces-calibrated",
            "content-stream-ascii85", "content-stream-lzw", "cyclic-page-tree", "encrypted-aes256-r6-empty-user-password",
            "encrypted-trailer", "hybrid-xref", "image-xobject-devicergb-flate", "malformed-content-stream",
            "multi-page-mixed-mediabox-rotate", "object-stream", "path-construction-rect-and-line",
            "shading-mesh-types-4-5-6-7", "standard14-font-fallback", "text-composite-cff-cidfonttype0-identity-h",
            "text-embedded-type1-font", "xref-stream-single-page")
    ];

    /// <summary>
    ///     The seeds of the <c>tex</c> target: small equations that between them use every construct of the TeX front end.
    ///     The first byte of a text also selects the display mode in the target (even: inline, odd: block), so both modes
    ///     are among the seeds.
    /// </summary>
    private static readonly (string Name, string Text)[] TexTexts =
    [
        ("letter", "x"),
        ("scripts", "x_i^2 + y'' - z_{n+1}^{k}"),
        ("fraction", @"\frac{a+b}{c-d} + \dfrac12 + \tfrac{x}{y}"),
        ("binomial", @"\binom{n}{k} = \frac{n!}{k!(n-k)!}"),
        ("infix-fraction", @"{a \over b} + {n \choose k}"),
        ("roots", @"\sqrt{x^2 + y^2} + \sqrt[3]{\frac{1}{2}}"),
        ("sum-limits", @"\sum_{i=0}^{n} i^2 = \frac{n(n+1)(2n+1)}{6}"),
        ("integral", @"\int_{-\infty}^{\infty} e^{-x^2}\,dx = \sqrt{\pi}"),
        ("product-limits", @"\prod\limits_{k=1}^{n} k \quad \lim_{x \to 0} \frac{\sin x}{x} = 1"),
        ("functions", @"\sin^2\theta + \cos^2\theta = 1 \qquad \log_2 8 = 3"),
        ("operatorname", @"\operatorname{rank}(A) + \operatorname*{argmax}_{x} f(x)"),
        ("greek", @"\alpha \beta \gamma \Delta \Omega \varepsilon \varphi \vartheta"),
        ("relations", @"a \leq b \neq c \approx d \in S \subseteq T \to U \Rightarrow V"),
        ("fonts", @"\mathbb{R}^n \mathcal{L} \mathfrak{g} \mathbf{v} \mathrm{d} \mathsf{A} \mathtt{x} \boldsymbol{\mu}"),
        ("text", @"x = 1 \text{ for } n \ge 0 \text{ and } $y$"),
        ("accents", @"\hat{x} + \bar{y} + \vec{v} + \dot{a} + \tilde{b} + \widehat{xyz} + \overline{AB} + \underline{CD}"),
        ("braces", @"\overbrace{a+b+c}^{3} + \underbrace{x+y}_{2}"),
        ("delimiters", @"\left( \frac{a}{b} \right) \left[ x \middle| y \right] \left. z \right\} \bigl( u \bigr) \Bigg| v"),
        ("matrix", @"\begin{pmatrix} a & b \\ c & d \end{pmatrix} \begin{bmatrix} 1 & 0 \\ 0 & 1 \end{bmatrix}"),
        ("determinant", @"\begin{vmatrix} a & b \\ c & d \end{vmatrix} = ad - bc"),
        ("cases", @"f(x) = \begin{cases} 1 & x > 0 \\ 0 & x \le 0 \end{cases}"),
        ("aligned", @"\begin{aligned} a &= b + c \\ &= d \\[2pt] e &= f \end{aligned}"),
        ("array", @"\begin{array}{c|lr} a & b & c \\ \hline d & e & f \end{array}"),
        ("spacing", @"a\,b\:c\;d\quad e\qquad f \! g ~ h \phantom{x} \displaystyle \sum"),
        ("arrows", @"\overset{a}{\to} \underset{b}{\Rightarrow} \xrightarrow[low]{high} \mapsto"),
        ("unsupported", @"\color{red} x \boxed{y} \unknown \def\a{b}"),
        ("escapes", @"\{ \} \% \$ \& \# \_ \| 100\% % a comment"),
        ("malformed-group", @"\frac{a}{b"),
        ("malformed-left", @"\left( x"),
        ("malformed-environment", @"\begin{matrix} a & b \end{pmatrix}"),
        ("double-script", "x^2^3 _"),
        ("empty-and-white-space", "  \n\t "),
        ("non-ascii", "\u00E9 \u2211 \uD83D\uDE00 \u03B1")
    ];

    /// <summary>
    ///     Writes the seeds.
    /// </summary>
    /// <param name="repositoryRoot">The root folder of the repository, which holds the source files.</param>
    /// <param name="corpusRoot">The folder that holds the corpus folder of each target.</param>
    /// <returns>The number of seed files written.</returns>
    internal static int Generate(string repositoryRoot, string corpusRoot)
    {
        var count = 0;
        foreach (var (target, name, source, prefix) in Copies)
        {
            var bytes = File.ReadAllBytes(Path.Combine(repositoryRoot, source));
            count += Write(corpusRoot, target, name, prefix is null ? bytes : [prefix.Value, .. bytes]);
        }

        count += WriteBmpSeeds(corpusRoot);
        foreach (var (name, text) in TexTexts)
        {
            count += Write(corpusRoot, "tex", name, Encoding.UTF8.GetBytes(text));
        }

        return count;
    }

    /// <summary>
    ///     Writes the BMP seeds, made by the BMP codec of the repository from small surfaces.
    /// </summary>
    /// <param name="corpusRoot">The folder that holds the corpus folder of each target.</param>
    /// <returns>The number of seed files written.</returns>
    private static int WriteBmpSeeds(string corpusRoot)
    {
        var count = 0;
        foreach (var (width, height, depth) in new[] { (1, 1, BmpBitDepth.Bit24), (3, 2, BmpBitDepth.Bit24), (5, 3, BmpBitDepth.Bit32), (16, 9, BmpBitDepth.Bit32) })
        {
            using var surface = new Surface(width, height);
            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    surface[x, y] = new Rgba32((byte)(x * 37 + 11), (byte)(y * 53 + 7), (byte)(x + y + 3), (byte)(255 - x));
                }
            }

            using var stream = new MemoryStream();
            BmpCodec.Save(surface, stream, depth);
            count += Write(corpusRoot, "codecs", $"bmp-{width}x{height}-{(int)depth}", stream.ToArray());
        }

        return count;
    }

    /// <summary>
    ///     Writes one seed file.
    /// </summary>
    /// <param name="corpusRoot">The folder that holds the corpus folder of each target.</param>
    /// <param name="target">The name of the target.</param>
    /// <param name="name">The name of the seed, without the extension.</param>
    /// <param name="bytes">The content of the seed.</param>
    /// <returns>1.</returns>
    private static int Write(string corpusRoot, string target, string name, byte[] bytes)
    {
        var folder = Path.Combine(corpusRoot, target);
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, name + ".seed"), bytes);
        return 1;
    }

    /// <summary>Lists the PngSuite files of the core test project.</summary>
    private static IEnumerable<(string, string, string, byte?)> Png(params string[] names) =>
        names.Select(n => ("codecs", "png-" + n, $"test/DemaConsulting.CanvasNet.Tests/PngSuite/{n}.png", (byte?)null));

    /// <summary>Lists the JPEG fixtures of the core test project.</summary>
    private static IEnumerable<(string, string, string, byte?)> Jpeg(params string[] names) =>
        names.Select(n => ("codecs", "jpeg-" + n, $"test/DemaConsulting.CanvasNet.Tests/JpegFixtures/{n}.jpg", (byte?)null));

    /// <summary>Lists the GIF fixtures of the core test project.</summary>
    private static IEnumerable<(string, string, string, byte?)> Gif(params string[] names) =>
        names.Select(n => ("codecs", "gif-" + n, $"test/DemaConsulting.CanvasNet.Tests/GifFixtures/{n}.gif", (byte?)null));

    /// <summary>Lists the TIFF fixtures of the core test project.</summary>
    private static IEnumerable<(string, string, string, byte?)> Tiff(params string[] names) =>
        names.Select(n => ("codecs", "tiff-" + n, $"test/DemaConsulting.CanvasNet.Tests/TiffFixtures/{n}.tiff", (byte?)null));

    /// <summary>Lists SVG files of a folder.</summary>
    private static IEnumerable<(string, string, string, byte?)> Svg(string folder, params string[] names) =>
        names.Select(n => ("svg", "fixture-" + n, $"{folder}/{n}.svg", (byte?)null));

    /// <summary>Lists the PPTX fixtures, which the <c>office</c> target reads with the PowerPoint selector byte.</summary>
    private static IEnumerable<(string, string, string, byte?)> Pptx(params string[] names) =>
        names.Select(n => ("office", "pptx-" + n, $"test/DemaConsulting.CanvasNet.Pptx.Tests/PptxFixtures/{n}.pptx", (byte?)PptxSelector));

    /// <summary>Lists the VSDX fixtures, which the <c>office</c> target reads with the Visio selector byte.</summary>
    private static IEnumerable<(string, string, string, byte?)> Vsdx(params string[] names) =>
        names.Select(n => ("office", "vsdx-" + n, $"test/DemaConsulting.CanvasNet.Vsdx.Tests/VsdxFixtures/{n}.vsdx", (byte?)VsdxSelector));

    /// <summary>Lists the PDF fixtures of the PDF test project.</summary>
    private static IEnumerable<(string, string, string, byte?)> Pdf(params string[] names) =>
        names.Select(n => ("pdf", "fixture-" + n, $"test/DemaConsulting.CanvasNet.Pdf.Tests/PdfFixtures/{n}.pdf", (byte?)null));
}
