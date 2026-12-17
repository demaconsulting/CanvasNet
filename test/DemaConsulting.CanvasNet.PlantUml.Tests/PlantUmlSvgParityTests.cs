using System.Text;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.PlantUml.Scenegraph;
using DemaConsulting.CanvasNet.Svg;

namespace DemaConsulting.CanvasNet.PlantUml.Tests;

/// <summary>
///     The parity harness of the SVG export: every diagram of the test corpus (the fixtures of every diagram type and the
///     documentation gallery) is drawn the raster way, written as SVG, loaded back through the current
///     <see cref="SvgCodec"/> renderer, and the two pictures are compared pixel by pixel.
/// </summary>
/// <remarks>
///     <para>
///         <b>What the comparison proves.</b> The SVG is the same scene as the raster picture, so the shapes agree to
///         within the arithmetic of the two renderers. What may differ is how each renderer rasterizes the same outline:
///         the raster painter fills the outline of every path and of every run of text, and the SVG renderer fills a
///         <c>path</c> through its shape code and a <c>text</c> through its own text path and layout, each with float
///         arithmetic that is not bit-identical. The comparison therefore allows a small channel difference on a small
///         fraction of the pixels: <see cref="ChannelTolerance"/> and <see cref="MaxDifferingFraction"/>.
///     </para>
///     <para>
///         <b>Fonts.</b> The SVG names the bundled Liberation faces first, which the renderer resolves to the same bundled
///         fonts without any font being registered, as the layout and the raster painter use them.
///     </para>
///     <para>
///         The pictures are composited over white before they are compared, so a pixel that is nearly transparent does not
///         count for its (meaningless) color channels.
///     </para>
/// </remarks>
public class PlantUmlSvgParityTests
{
    /// <summary>
    ///     The largest difference of one color channel (0 to 255, after compositing over white) that still counts as the same
    ///     pixel: two levels of rounding, as for the MathML export. A shape that is wrong or misplaced by even a fraction of
    ///     a pixel changes the edge pixels by tens of levels, so the tolerance cannot hide it.
    /// </summary>
    internal const int ChannelTolerance = 2;

    /// <summary>
    ///     The largest fraction of the pixels that may differ by more than <see cref="ChannelTolerance"/>: a tenth of a
    ///     percent, as for the MathML export (see
    ///     <see cref="CanvasNetPlantUml_ParityHarness_DetectsAPictureShiftedByOnePixel"/> for what it still catches).
    /// </summary>
    internal const double MaxDifferingFraction = 0.001;

    /// <summary>The curve flattening tolerance, in pixels, of the SVG renderer (the default of the core path filler).</summary>
    internal const float SvgRendererFlattenTolerance = 0.25f;

    /// <summary>
    ///     The options with which the parity harness draws an SVG: the fonts installed on the host are not used. The parity
    ///     must not depend on the host's fonts. The text of the SVG names Liberation Sans first and the SVG renderer looks
    ///     a named family up among the installed fonts before it falls back to the bundled one, whereas the raster painter
    ///     never uses installed fonts; a host with another build of that family would draw other glyphs and the comparison
    ///     of the geometry and the scene would then differ from machine to machine.
    /// </summary>
    internal static readonly SvgLoadOptions BundledFontsOnly = new() { UseSystemFonts = false };

    /// <summary>
    ///     Draws an SVG with the bundled fonts only (see <see cref="BundledFontsOnly"/>).
    /// </summary>
    /// <param name="stream">The SVG text.</param>
    /// <param name="width">The width of the picture.</param>
    /// <param name="height">The height of the picture.</param>
    /// <returns>The picture.</returns>
    internal static Surface LoadSvg(Stream stream, int width, int height) => SvgCodec.Load(stream, width, height, null, BundledFontsOnly);

    /// <summary>
    ///     The largest channel difference between the production raster picture and the picture drawn from the SVG, which
    ///     differ in how finely they flatten curves.
    /// </summary>
    internal const int ProductionChannelBound = 64;

    /// <summary>The largest fraction of the pixels of the production picture that may differ from the SVG picture.</summary>
    internal const double ProductionMaxDifferingFraction = 0.05;

    /// <summary>The corpus folders below the test assembly, each with the file pattern of its diagrams and how many it holds.</summary>
    private static readonly (string Folder, string Pattern, int Count)[] CorpusFolders =
    [
        ("Fixtures/sequence", "*.puml", 19),
        ("Fixtures/activity", "*.puml", 22),
        ("Fixtures/class", "*.puml", 14),
        ("Fixtures/object", "*.puml", 4),
        ("Fixtures/state", "*.puml", 13),
        ("Fixtures/usecase", "*.puml", 7),
        ("Fixtures/component", "*.puml", 8),
        ("Fixtures/deployment", "*.puml", 6),
        ("Fixtures/include", "*.puml", 1),
        ("Gallery", "plantuml-*.puml", 18),
    ];

    /// <summary>
    ///     Gets the diagrams of the corpus, for the theories.
    /// </summary>
    /// <returns>The folder and the file name of each diagram.</returns>
    public static TheoryData<string, string> Corpus()
    {
        var data = new TheoryData<string, string>();
        foreach (var (folder, pattern, _) in CorpusFolders)
        {
            foreach (var path in Directory.GetFiles(Path.Join(AppContext.BaseDirectory, folder), pattern).Order(StringComparer.Ordinal))
            {
                data.Add(folder, Path.GetFileName(path));
            }
        }

        return data;
    }

    /// <summary>
    ///     Validates that a diagram drawn from its SVG is the diagram drawn onto a surface, at the natural scale over its
    ///     own background.
    /// </summary>
    /// <param name="folder">The corpus folder.</param>
    /// <param name="name">The file name of the diagram.</param>
    [Theory]
    [MemberData(nameof(Corpus))]
    public void CanvasNetPlantUml_SvgExport_MatchesRasterAtNaturalScale(string folder, string name)
    {
        // Arrange
        var document = PlantUmlDocument.Open(Path.Join(AppContext.BaseDirectory, folder, name));
        var options = new PlantUmlRenderOptions { Scale = 1 };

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
    ///     Validates that the parity holds at a larger scale and over a background, where the sizes and the positions take
    ///     other values.
    /// </summary>
    /// <param name="folder">The corpus folder.</param>
    /// <param name="name">The file name of the diagram.</param>
    [Theory]
    [MemberData(nameof(Corpus))]
    public void CanvasNetPlantUml_SvgExport_MatchesRasterAtLargerScaleOverBackground(string folder, string name)
    {
        // Arrange
        var document = PlantUmlDocument.Open(Path.Join(AppContext.BaseDirectory, folder, name));
        var options = new PlantUmlRenderOptions { Scale = 2.5, Background = new Rgba32(250, 240, 200, 255) };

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
    ///     Validates that the parity holds when the picture has an exact size that the diagram is fitted into.
    /// </summary>
    /// <param name="folder">The corpus folder.</param>
    /// <param name="name">The file name of the diagram.</param>
    [Theory]
    [MemberData(nameof(Corpus))]
    public void CanvasNetPlantUml_SvgExport_MatchesRasterInAFittedBox(string folder, string name)
    {
        // Arrange
        var document = PlantUmlDocument.Open(Path.Join(AppContext.BaseDirectory, folder, name));
        var options = new PlantUmlRenderOptions();

        // Act
        var (raster, fromSvg, _) = RenderBoth(document, options, (320, 240));
        using (raster)
        using (fromSvg)
        {
            // Assert
            AssertParity(raster, fromSvg, $"{folder}/{name} in 320x240");
        }
    }

    /// <summary>
    ///     Validates that the production raster picture (curves flattened at 0.1 pixel) differs from the picture drawn from
    ///     the SVG (curves flattened at 0.25 pixel by the SVG renderer) only by that flattening: no pixel differs by more
    ///     than <see cref="ProductionChannelBound"/> levels (the deviation of a curve from its polyline is at most 0.25
    ///     pixel, which changes the coverage of an edge pixel by at most a quarter of the range), and at most
    ///     <see cref="ProductionMaxDifferingFraction"/> of the pixels differ at all by more than <see cref="ChannelTolerance"/>.
    ///     A misplaced shape or glyph is far outside both bounds (see
    ///     <see cref="CanvasNetPlantUml_ParityHarness_DetectsAPictureShiftedByOnePixel"/>).
    /// </summary>
    /// <param name="folder">The corpus folder.</param>
    /// <param name="name">The file name of the diagram.</param>
    [Theory]
    [MemberData(nameof(Corpus))]
    public void CanvasNetPlantUml_SvgExport_ProductionRasterDiffersOnlyByCurveFlattening(string folder, string name)
    {
        // Arrange
        var document = PlantUmlDocument.Open(Path.Join(AppContext.BaseDirectory, folder, name));
        var options = new PlantUmlRenderOptions { Scale = 1 };
        var token = TestContext.Current.CancellationToken;

        // Act
        using var production = document.Render(options, token);
        var picture = document.RenderSvg(options, token);
        using var stream = new MemoryStream(new UTF8Encoding(false).GetBytes(picture.ToSvgText()));
        using var fromSvg = LoadSvg(stream, picture.Width, picture.Height);
        var (max, differing, total) = Compare(production, fromSvg, ChannelTolerance);

        // Assert
        Assert.True(max <= ProductionChannelBound, $"{folder}/{name}: the largest channel difference is {max}");
        Assert.True(
            (double)differing / total <= ProductionMaxDifferingFraction,
            $"{folder}/{name}: {differing} of {total} pixels differ by more than {ChannelTolerance}");
    }

    /// <summary>
    ///     Validates that the corpus is not vacuous: every folder holds exactly the diagrams the theories are written for (an
    ///     absent or emptied folder would let every theory pass with no case), so the harness draws all of them.
    /// </summary>
    [Fact]
    public void CanvasNetPlantUml_ParityHarness_CorpusHasEveryExpectedDiagram()
    {
        // Arrange and Act
        var counts = CorpusFolders.Select(c => (c.Folder, Count: Directory.GetFiles(Path.Join(AppContext.BaseDirectory, c.Folder), c.Pattern).Length)).ToList();

        // Assert
        Assert.Equal(CorpusFolders.Select(c => (c.Folder, c.Count)), counts);
        Assert.Equal(112, counts.Sum(c => c.Count));
    }

    /// <summary>
    ///     Validates that the harness is not vacuous: the same picture moved by one pixel is far outside the tolerance.
    /// </summary>
    [Fact]
    public void CanvasNetPlantUml_ParityHarness_DetectsAPictureShiftedByOnePixel()
    {
        // Arrange
        var document = PlantUmlDocument.Open(Path.Join(AppContext.BaseDirectory, "Fixtures/sequence", "01-basic.puml"));
        var (raster, fromSvg, _) = RenderBoth(document, new PlantUmlRenderOptions { Scale = 1 }, null);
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
    ///     Renders a diagram onto a surface, and again from its SVG through the SVG renderer.
    /// </summary>
    /// <param name="document">The diagram.</param>
    /// <param name="options">The render options.</param>
    /// <param name="box">The exact picture size, or null for the natural size.</param>
    /// <returns>The raster picture, the picture rendered from the SVG, and the SVG picture.</returns>
    internal static (Surface Raster, Surface FromSvg, PlantUmlSvgPicture Svg) RenderBoth(PlantUmlDocument document, PlantUmlRenderOptions options, (int Width, int Height)? box)
    {
        var token = TestContext.Current.CancellationToken;
        var raster = RasterAtSvgFlattening(document, options, box, token);
        try
        {
            var picture = box is { } fit ? document.RenderSvg(fit.Width, fit.Height, options, token) : document.RenderSvg(options, token);
            using var stream = new MemoryStream(new UTF8Encoding(false).GetBytes(picture.ToSvgText()));
            return (raster, LoadSvg(stream, picture.Width, picture.Height), picture);
        }
        catch
        {
            raster.Dispose();
            throw;
        }
    }

    /// <summary>
    ///     Renders a diagram onto a surface the way <see cref="PlantUmlDocument.Render(PlantUmlRenderOptions?, CancellationToken)"/>
    ///     does (the same scene, size, placement, and background), but with the curve flattening of the SVG renderer.
    /// </summary>
    /// <remarks>
    ///     The raster painter fills the curves of its paths with a flattening tolerance of 0.1 pixel and the SVG renderer
    ///     with the 0.25 pixel of the core filler, so curved edges (glyphs, rounded corners) differ by up to a few tens of
    ///     levels on their edge pixels between the two renderers however exact the SVG is. Comparing at one tolerance
    ///     leaves what the test is about, the scene (shapes, text, positions, colors, order), and shows the differences of
    ///     the geometry as they are; the production picture itself is compared within the flattening bound by
    ///     <see cref="CanvasNetPlantUml_SvgExport_ProductionRasterDiffersOnlyByCurveFlattening"/>.
    /// </remarks>
    /// <param name="document">The diagram.</param>
    /// <param name="options">The render options.</param>
    /// <param name="box">The exact picture size, or null for the natural size.</param>
    /// <param name="token">The cancellation token.</param>
    /// <param name="flattenTolerance">The flattening tolerance of the painter, the one of the SVG renderer by default.</param>
    /// <returns>The picture.</returns>
    private static Surface RasterAtSvgFlattening(PlantUmlDocument document, PlantUmlRenderOptions options, (int Width, int Height)? box, CancellationToken token, float flattenTolerance = SvgRendererFlattenTolerance)
    {
        var scene = document.LayoutScene(options, token);
        var natural = box is null ? document.Measure(options, token) : default;
        var (width, height, placement) = box is { } fit
            ? (fit.Width, fit.Height, ScenePlacement.Fit(scene.ViewBox, fit.Width, fit.Height))
            : (natural.Width, natural.Height, ScenePlacement.Uniform(scene.ViewBox, options.Scale * scene.Scale));
        var painter = new ScenePainter(new TextLayout(TextLayout.CreateFontResolver()), options.Limits.MaxPaintedPixels) { FlattenTolerance = flattenTolerance };
        return painter.Paint(scene, width, height, placement, options.Background ?? scene.Background, token);
    }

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
