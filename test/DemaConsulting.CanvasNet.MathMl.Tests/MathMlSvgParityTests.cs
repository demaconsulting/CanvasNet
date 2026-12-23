using System.Text;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Fonts;
using DemaConsulting.CanvasNet.MathMl.Layout;
using DemaConsulting.CanvasNet.Svg;

namespace DemaConsulting.CanvasNet.MathMl.Tests;

/// <summary>
///     The parity harness of the SVG export: every equation of the test corpus (the reference fixtures, the Firefox
///     fixtures, and both documentation galleries) is drawn the raster way, written as SVG, loaded back through the
///     current <see cref="SvgCodec"/> renderer, and the two pictures are compared pixel by pixel.
/// </summary>
/// <remarks>
///     <para>
///         <b>What the comparison proves.</b> The SVG is the same layout as the raster picture, so the shapes agree to
///         within the arithmetic of the two renderers. What may differ is how each renderer rasterizes the same outline:
///         the raster painter fills the outline of each glyph, and the SVG renderer fills the outline of a <c>text</c>
///         glyph through its own text path and a <c>path</c> or <c>rect</c> through its shape code, each with float
///         arithmetic that is not bit-identical. The comparison therefore allows a small channel difference on a small
///         fraction of the pixels: <see cref="ChannelTolerance"/> and <see cref="MaxDifferingFraction"/>.
///     </para>
///     <para>
///         <b>Fonts.</b> The SVG names the math font <c>Noto Sans Math</c>. The renderer does not know that name
///         (it resolves the Liberation families), so the harness registers the math font under it, the way a
///         caller of <see cref="SvgCodec"/> supplies a font; the fallback glyphs come from the same standard chain in both
///         renderers (<see cref="DemaConsulting.CanvasNet.Fonts.FontChain"/>).
///     </para>
///     <para>
///         The pictures are composited over white before they are compared, so a pixel that is nearly transparent does not
///         count for its (meaningless) color channels.
///     </para>
/// </remarks>
public class MathMlSvgParityTests
{
    /// <summary>
    ///     The largest difference of one color channel (0 to 255, after compositing over white) that still counts as the same
    ///     pixel: two levels of rounding. Across the corpus at three scales and sizes the largest difference measured is one
    ///     level, on at most two pixels of a picture; a shape that is wrong or misplaced by even a fraction of a pixel
    ///     changes the edge pixels by tens of levels, so the tolerance cannot hide it.
    /// </summary>
    internal const int ChannelTolerance = 2;

    /// <summary>
    ///     The largest fraction of the pixels that may differ by more than <see cref="ChannelTolerance"/>: a tenth of a
    ///     percent. None differs at all today (the largest difference measured is within the tolerance); the allowance
    ///     leaves room for the single-precision arithmetic of another runtime or processor without letting a misplaced
    ///     glyph through (see <see cref="CanvasNetMathMl_ParityHarness_DetectsAPictureShiftedByOnePixel"/>).
    /// </summary>
    internal const double MaxDifferingFraction = 0.001;

    /// <summary>
    ///     The options with which the parity harness draws an SVG: the fonts installed on the host are not used. The parity
    ///     must not depend on the host's fonts. The bundled math font is registered under the family the SVG names first,
    ///     but a family that the registration does not cover (a fallback in the chain) is looked up among the installed
    ///     fonts before the bundled ones, whereas the raster render never uses installed fonts; a host with another font
    ///     of that name would draw other glyphs and the comparison would differ from machine to machine.
    /// </summary>
    internal static readonly SvgLoadOptions BundledFontsOnly = new() { UseSystemFonts = false };

    /// <summary>The corpus folders below the test assembly, each with the file pattern of its equations.</summary>
    private static readonly (string Folder, string Pattern)[] CorpusFolders =
    [
        ("Fixtures/reference", "*.mml"),
        ("Fixtures/reference-firefox", "*.mml"),
        ("Gallery", "mathml-*.mml"),
        ("ReadmeGallery", "*.mml"),
    ];

    /// <summary>
    ///     Gets the equations of the corpus, for the theories.
    /// </summary>
    /// <returns>The folder and the file name of each equation.</returns>
    public static TheoryData<string, string> Corpus()
    {
        var data = new TheoryData<string, string>();
        foreach (var (folder, pattern) in CorpusFolders)
        {
            foreach (var path in Directory.GetFiles(Path.Join(AppContext.BaseDirectory, folder), pattern).Order(StringComparer.Ordinal))
            {
                data.Add(folder, Path.GetFileName(path));
            }
        }

        return data;
    }

    /// <summary>
    ///     Validates that an equation drawn from its SVG is the equation drawn onto a surface, at the natural scale.
    /// </summary>
    /// <param name="folder">The corpus folder.</param>
    /// <param name="name">The file name of the equation.</param>
    [Theory]
    [MemberData(nameof(Corpus))]
    public void CanvasNetMathMl_SvgExport_MatchesRasterAtNaturalScale(string folder, string name)
    {
        // Arrange
        var document = MathMlDocument.Open(Path.Join(AppContext.BaseDirectory, folder, name));
        var options = new MathMlRenderOptions { Scale = 1 };

        // Act
        var (raster, fromSvg, picture) = RenderBoth(document, options, null);
        using (raster)
        using (fromSvg)
        {
            // Assert
            AssertParity(raster, fromSvg, $"{folder}/{name}");
            Assert.Equal((raster.Width, raster.Height), (picture.Width, picture.Height));
        }
    }

    /// <summary>
    ///     Validates that the parity holds at a larger scale and over a background, where the glyph sizes and the
    ///     positions take other values.
    /// </summary>
    /// <param name="folder">The corpus folder.</param>
    /// <param name="name">The file name of the equation.</param>
    [Theory]
    [MemberData(nameof(Corpus))]
    public void CanvasNetMathMl_SvgExport_MatchesRasterAtLargerScaleOverBackground(string folder, string name)
    {
        // Arrange
        var document = MathMlDocument.Open(Path.Join(AppContext.BaseDirectory, folder, name));
        var options = new MathMlRenderOptions { Scale = 2.5, Background = new Rgba32(250, 240, 200, 255) };

        // Act
        var (raster, fromSvg, _) = RenderBoth(document, options, null);
        using (raster)
        using (fromSvg)
        {
            // Assert
            AssertParity(raster, fromSvg, $"{folder}/{name} at scale 2.5");
        }
    }

    /// <summary>
    ///     Validates that the parity holds when the picture has an exact size that the equation is fitted into.
    /// </summary>
    /// <param name="folder">The corpus folder.</param>
    /// <param name="name">The file name of the equation.</param>
    [Theory]
    [MemberData(nameof(Corpus))]
    public void CanvasNetMathMl_SvgExport_MatchesRasterInAFittedBox(string folder, string name)
    {
        // Arrange
        var document = MathMlDocument.Open(Path.Join(AppContext.BaseDirectory, folder, name));
        var options = new MathMlRenderOptions();

        // Act
        var (raster, fromSvg, _) = RenderBoth(document, options, (320, 120));
        using (raster)
        using (fromSvg)
        {
            // Assert
            AssertParity(raster, fromSvg, $"{folder}/{name} in 320x120");
        }
    }

    /// <summary>
    ///     Validates that the harness is not vacuous: the same picture moved by one pixel is far outside the tolerance.
    /// </summary>
    [Fact]
    public void CanvasNetMathMl_ParityHarness_DetectsAPictureShiftedByOnePixel()
    {
        // Arrange
        var document = MathMlDocument.Open(Path.Join(AppContext.BaseDirectory, "Fixtures/reference", "mfrac-basic.mml"));
        var (raster, fromSvg, _) = RenderBoth(document, new MathMlRenderOptions { Scale = 1 }, null);
        using var shifted = new Surface(raster.Width, raster.Height);
        using (raster)
        using (fromSvg)
        {
            // Act
            for (var y = 0; y < fromSvg.Height; y++)
            {
                fromSvg.GetRowSpan(y)[..^1].CopyTo(shifted.GetRowSpan(y)[1..]);
            }

            var (_, differing, total) = Compare(raster, shifted, ChannelTolerance);

            // Assert
            Assert.True((double)differing / total > 10 * MaxDifferingFraction, $"{differing} of {total} pixels differ");
        }
    }

    /// <summary>
    ///     Renders an equation onto a surface, and again from its SVG through the SVG renderer.
    /// </summary>
    /// <param name="document">The equation.</param>
    /// <param name="options">The render options.</param>
    /// <param name="box">The exact picture size, or null for the natural size.</param>
    /// <returns>The raster picture, the picture rendered from the SVG, and the SVG picture.</returns>
    internal static (Surface Raster, Surface FromSvg, MathMlSvgPicture Svg) RenderBoth(MathMlDocument document, MathMlRenderOptions options, (int Width, int Height)? box)
    {
        var token = TestContext.Current.CancellationToken;
        var raster = box is { } size ? document.Render(size.Width, size.Height, options, token) : document.Render(options, token);
        try
        {
            var picture = box is { } fit ? document.RenderSvg(fit.Width, fit.Height, options, token) : document.RenderSvg(options, token);
            var fonts = new Dictionary<string, TrueTypeFont>(StringComparer.OrdinalIgnoreCase)
            {
                [MathMlSvgBuilder.BundledFontFamily] = MathFontPrimary(),
            };
            using var stream = new MemoryStream(new UTF8Encoding(false).GetBytes(picture.ToSvgText()));
            return (raster, SvgCodec.Load(stream, picture.Width, picture.Height, fonts, BundledFontsOnly), picture);
        }
        catch
        {
            raster.Dispose();
            throw;
        }
    }

    /// <summary>
    ///     Gets the bundled math font, the one the SVG names.
    /// </summary>
    /// <returns>The font.</returns>
    private static TrueTypeFont MathFontPrimary() => MathFont.Default.Primary;

    /// <summary>
    ///     Asserts that two pictures agree within the tolerance.
    /// </summary>
    /// <param name="expected">The raster picture.</param>
    /// <param name="actual">The picture rendered from the SVG.</param>
    /// <param name="what">What is compared, for the message.</param>
    internal static void AssertParity(Surface expected, Surface actual, string what)
    {
        Assert.Equal((expected.Width, expected.Height), (actual.Width, actual.Height));
        var (max, differing, total) = Compare(expected, actual, ChannelTolerance);
        var fraction = (double)differing / total;
        Assert.True(
            fraction <= MaxDifferingFraction,
            $"{what}: {differing} of {total} pixels ({fraction:P3}) differ by more than {ChannelTolerance}; the largest channel difference is {max}");
    }

    /// <summary>
    ///     Compares two pictures after compositing them over white.
    /// </summary>
    /// <param name="a">The first picture.</param>
    /// <param name="b">The second picture, of the same size.</param>
    /// <param name="tolerance">The largest channel difference that counts as the same pixel.</param>
    /// <returns>The largest channel difference, the number of pixels that differ by more than the tolerance, and the number of pixels.</returns>
    internal static (int Max, int Differing, int Total) Compare(Surface a, Surface b, int tolerance)
    {
        var max = 0;
        var differing = 0;
        for (var y = 0; y < a.Height; y++)
        {
            var rowA = a.GetRowSpan(y);
            var rowB = b.GetRowSpan(y);
            for (var x = 0; x < rowA.Length; x++)
            {
                var worst = Math.Max(
                    Math.Max(Math.Abs(OverWhite(rowA[x].R, rowA[x].A) - OverWhite(rowB[x].R, rowB[x].A)), Math.Abs(OverWhite(rowA[x].G, rowA[x].A) - OverWhite(rowB[x].G, rowB[x].A))),
                    Math.Abs(OverWhite(rowA[x].B, rowA[x].A) - OverWhite(rowB[x].B, rowB[x].A)));
                max = Math.Max(max, worst);
                if (worst > tolerance)
                {
                    differing++;
                }
            }
        }

        return (max, differing, a.Width * a.Height);
    }

    /// <summary>
    ///     Composites a color channel over white.
    /// </summary>
    /// <param name="channel">The channel value of a straight-alpha pixel.</param>
    /// <param name="alpha">The alpha of the pixel.</param>
    /// <returns>The channel value over white.</returns>
    private static int OverWhite(byte channel, byte alpha) => ((channel * alpha) + (255 * (255 - alpha)) + 127) / 255;
}
