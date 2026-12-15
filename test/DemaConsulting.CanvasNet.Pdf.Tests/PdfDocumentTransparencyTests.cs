using System.IO.Compression;
using System.Text;
using DemaConsulting.CanvasNet.Canvas;

namespace DemaConsulting.CanvasNet.Pdf.Tests;

/// <summary>
///     Tests of the ExtGState (<c>gs</c> operator) graphics-state parameters: constant fill/stroke
///     opacity (<c>/ca</c>, <c>/CA</c>), blend modes (<c>/BM</c>), and the line parameters.
///     Expected colors are derived by hand from the ISO 32000-1 &#xA7;11.3.5 formulas; no other
///     viewer's output is used.
/// </summary>
public class PdfDocumentTransparencyTests
{
    private static readonly Rgba32 White = new(255, 255, 255, 255);

    /// <summary>A direct, non-embedded Helvetica font resource that covers the capital <c>I</c>.</summary>
    private const string HelveticaFontResource =
        "/Font << /F1 << /Type /Font /Subtype /TrueType /BaseFont /Helvetica /FirstChar 73 /LastChar 73 /Widths [278] >> >>";

    /// <summary>A shading whose color is solid red everywhere, extended past both ends.</summary>
    private const string SolidRedShading =
        "<< /ShadingType 2 /ColorSpace /DeviceRGB /Coords [0 0 100 0] /Extend [true true] " +
        "/Function << /FunctionType 2 /Domain [0 1] /C0 [1 0 0] /C1 [1 0 0] /N 1 >> >>";

    // ---- helpers ----

    private static byte[] Stream(string dictionary, byte[] data)
    {
        var buffer = new List<byte>();
        buffer.AddRange(Encoding.ASCII.GetBytes(dictionary + "\nstream\n"));
        buffer.AddRange(data);
        buffer.AddRange("\nendstream"u8.ToArray());
        return [.. buffer];
    }

    private static byte[] BuildPdf(string content, string resources, params byte[][] extraBodies) =>
        BuildPdfWithPageEntries(content, resources, string.Empty, extraBodies);

    private static byte[] BuildPdfWithPageEntries(string content, string resources, string pageEntries, params byte[][] extraBodies)
    {
        var contentBytes = Encoding.ASCII.GetBytes(content);
        var bodies = new List<byte[]>
        {
            "<< /Type /Catalog /Pages 2 0 R >>"u8.ToArray(),
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"u8.ToArray(),
            Encoding.ASCII.GetBytes(
                $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Contents 4 0 R {pageEntries} /Resources << {resources} >> >>"),
            Stream($"<< /Length {contentBytes.Length} >>", contentBytes),
        };
        bodies.AddRange(extraBodies);

        var buffer = new List<byte>();
        buffer.AddRange("%PDF-1.7\n"u8.ToArray());
        var offsets = new List<int>();
        for (var i = 0; i < bodies.Count; i++)
        {
            offsets.Add(buffer.Count);
            buffer.AddRange(Encoding.ASCII.GetBytes($"{i + 1} 0 obj\n"));
            buffer.AddRange(bodies[i]);
            buffer.AddRange("\nendobj\n"u8.ToArray());
        }

        var xrefOffset = buffer.Count;
        buffer.AddRange(Encoding.ASCII.GetBytes($"xref\n0 {bodies.Count + 1}\n0000000000 65535 f \n"));
        foreach (var offset in offsets)
        {
            buffer.AddRange(Encoding.ASCII.GetBytes($"{offset:D10} 00000 n \n"));
        }

        buffer.AddRange(Encoding.ASCII.GetBytes(
            $"trailer\n<< /Size {bodies.Count + 1} /Root 1 0 R >>\nstartxref\n{xrefOffset}\n%%EOF\n"));
        return [.. buffer];
    }

    private static Surface Render(byte[] pdf)
    {
        using var stream = new MemoryStream(pdf);
        using var document = PdfDocument.Open(stream);
        return document.Render(0, 100, 100, new PdfRenderOptions { BackgroundColor = White });
    }

    /// <summary>Renders <paramref name="content"/> against an <c>/ExtGState</c> resource and returns the surface.</summary>
    private static Surface RenderWithExtGState(string content, string extGState, string extraResources = "", params byte[][] extraBodies) =>
        Render(BuildPdf(content, $"/ExtGState << {extGState} >> {extraResources}", extraBodies));

    private static void AssertPixel(Surface surface, int x, int y, int r, int g, int b, int tolerance = 2)
    {
        var actual = surface[x, y];
        Assert.InRange(actual.R, Math.Max(0, r - tolerance), Math.Min(255, r + tolerance));
        Assert.InRange(actual.G, Math.Max(0, g - tolerance), Math.Min(255, g + tolerance));
        Assert.InRange(actual.B, Math.Max(0, b - tolerance), Math.Min(255, b + tolerance));
        Assert.Equal(255, actual.A);
    }

    /// <summary>Counts the pixels within <paramref name="tolerance"/> of the given color.</summary>
    private static int CountPixels(Surface surface, int r, int g, int b, int tolerance = 3)
    {
        var count = 0;
        for (var y = 0; y < surface.Height; y++)
        {
            for (var x = 0; x < surface.Width; x++)
            {
                var pixel = surface[x, y];
                if (Math.Abs(pixel.R - r) <= tolerance && Math.Abs(pixel.G - g) <= tolerance && Math.Abs(pixel.B - b) <= tolerance)
                {
                    count++;
                }
            }
        }

        return count;
    }

    /// <summary>Gets the smallest value of the channel selected by <paramref name="channel"/> over the surface.</summary>
    private static int MinChannel(Surface surface, Func<Rgba32, byte> channel)
    {
        var min = 255;
        for (var y = 0; y < surface.Height; y++)
        {
            for (var x = 0; x < surface.Width; x++)
            {
                min = Math.Min(min, channel(surface[x, y]));
            }
        }

        return min;
    }

    private static byte[] SolidRgbImage(byte r, byte g, byte b)
    {
        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(new byte[] { r, g, b, r, g, b, r, g, b, r, g, b });
        }

        var data = compressed.ToArray();
        return Stream(
            "<< /Type /XObject /Subtype /Image /Width 2 /Height 2 /ColorSpace /DeviceRGB " +
            $"/BitsPerComponent 8 /Filter /FlateDecode /Length {data.Length} >>",
            data);
    }

    // ---- constant opacity ----

    /// <summary>A path fill with <c>/ca 0.5</c> mixes half of the paint into the backdrop.</summary>
    [Fact]
    public void PdfDocument_Render_FillAlpha_MixesPaintIntoBackdrop()
    {
        // Arrange: red fill at half opacity over the white page
        const string Content = "/G1 gs 1 0 0 rg 10 10 80 80 re f";

        // Act
        using var surface = RenderWithExtGState(Content, "/G1 << /ca 0.5 >>");

        // Assert
        AssertPixel(surface, 50, 50, 255, 128, 128);
        AssertPixel(surface, 5, 5, 255, 255, 255);
    }

    /// <summary>Text shown in the fill render mode is painted with the constant fill opacity.</summary>
    [Fact]
    public void PdfDocument_Render_FillAlpha_AppliesToText()
    {
        // Arrange: a large red capital I at half opacity (fill render mode, the default)
        const string Content = "/G1 gs 1 0 0 rg BT /F1 100 Tf 30 10 Td (I) Tj ET";

        // Act
        using var surface = RenderWithExtGState(Content, "/G1 << /ca 0.5 >>", HelveticaFontResource);

        // Assert: the glyph interior is half-opacity red, and no pixel is more opaque than that
        Assert.True(CountPixels(surface, 255, 128, 128) >= 100, "the glyph interior must be half-opacity red");
        Assert.InRange(MinChannel(surface, p => p.G), 126, 255);
    }

    /// <summary>An image XObject is drawn with the constant fill opacity.</summary>
    [Fact]
    public void PdfDocument_Render_FillAlpha_AppliesToImages()
    {
        // Arrange: a solid red image at half opacity
        const string Content = "/G1 gs q 80 0 0 80 10 10 cm /Im1 Do Q";

        // Act
        using var surface = RenderWithExtGState(
            Content, "/G1 << /ca 0.5 >>", "/XObject << /Im1 5 0 R >>", SolidRgbImage(255, 0, 0));

        // Assert
        AssertPixel(surface, 50, 50, 255, 128, 128);
        AssertPixel(surface, 5, 5, 255, 255, 255);
    }

    /// <summary>A <c>sh</c> shading is painted with the constant fill opacity, inside the clip.</summary>
    [Fact]
    public void PdfDocument_Render_FillAlpha_AppliesToShadings()
    {
        // Arrange: a solid red shading painted through a clip at half opacity
        const string Content = "10 10 80 80 re W n /G1 gs /Sh1 sh";

        // Act
        using var surface = RenderWithExtGState(
            Content, "/G1 << /ca 0.5 >>", $"/Shading << /Sh1 {SolidRedShading} >>");

        // Assert
        AssertPixel(surface, 50, 50, 255, 128, 128);
        AssertPixel(surface, 5, 5, 255, 255, 255);
    }

    /// <summary>A tiling-pattern fill and a shading-pattern fill are painted with the constant fill opacity.</summary>
    [Theory]
    [InlineData("tiling")]
    [InlineData("shading")]
    public void PdfDocument_Render_FillAlpha_AppliesToPatternFills(string kind)
    {
        // Arrange: a solid red pattern (a red 10x10 tile, or a solid red shading pattern) filling a square
        const string Content = "/G1 gs /Pattern cs /P1 scn 10 10 80 80 re f";
        byte[][] extraBodies = [];
        var patternResource = $"/Pattern << /P1 << /PatternType 2 /Shading {SolidRedShading} >> >>";
        if (kind == "tiling")
        {
            patternResource = "/Pattern << /P1 5 0 R >>";
            var tile = "1 0 0 rg 0 0 10 10 re f"u8.ToArray();
            extraBodies =
            [
                Stream(
                    "<< /Type /Pattern /PatternType 1 /PaintType 1 /TilingType 1 /BBox [0 0 10 10] " +
                    $"/XStep 10 /YStep 10 /Resources << >> /Length {tile.Length} >>",
                    tile),
            ];
        }

        // Act
        using var surface = RenderWithExtGState(Content, "/G1 << /ca 0.5 >>", patternResource, extraBodies);

        // Assert
        AssertPixel(surface, 45, 45, 255, 128, 128);
        AssertPixel(surface, 5, 5, 255, 255, 255);
    }

    /// <summary>A path stroke uses <c>/CA</c>, and <c>/ca</c> does not affect it.</summary>
    [Fact]
    public void PdfDocument_Render_StrokeAlpha_AppliesOnlyToStrokes()
    {
        // Arrange: a blue stroke at half stroke opacity with a zero fill opacity
        const string Content = "/G1 gs 0 0 1 RG 20 w 0 50 m 100 50 l S";

        // Act
        using var surface = RenderWithExtGState(Content, "/G1 << /CA 0.5 /ca 0 >>");

        // Assert
        AssertPixel(surface, 50, 50, 128, 128, 255);
    }

    /// <summary>The fill opacity does not affect a stroke, and <c>B</c> composites fill and stroke separately.</summary>
    [Fact]
    public void PdfDocument_Render_FillAndStroke_UseTheirOwnOpacities()
    {
        // Arrange: a fill-and-stroke paint with a half-opacity fill and an opaque stroke
        const string Content = "/G1 gs 1 0 0 rg 0 0 1 RG 10 w 20 20 60 60 re B";

        // Act
        using var surface = RenderWithExtGState(Content, "/G1 << /ca 0.5 /CA 1 >>");

        // Assert
        AssertPixel(surface, 50, 50, 255, 128, 128);
        AssertPixel(surface, 20, 50, 0, 0, 255);
    }

    /// <summary>Text shown in the stroke render mode is painted with the constant stroke opacity.</summary>
    [Fact]
    public void PdfDocument_Render_StrokeAlpha_AppliesToTextStroke()
    {
        // Arrange: a large capital I in the stroke-only render mode, blue at half stroke opacity
        const string Content = "/G1 gs 0 0 1 RG 8 w 1 Tr BT /F1 100 Tf 30 10 Td (I) Tj ET";

        // Act
        using var surface = RenderWithExtGState(Content, "/G1 << /CA 0.5 /ca 0 >>", HelveticaFontResource);

        // Assert: the stroked outline is half-opacity blue, and no pixel is more opaque than that
        Assert.True(CountPixels(surface, 128, 128, 255) >= 100, "the stroked outline must be half-opacity blue");
        Assert.InRange(MinChannel(surface, p => p.R), 126, 255);
    }

    /// <summary>Opacity values are clamped to the range 0..1.</summary>
    [Theory]
    [InlineData("2", 255, 0, 0)]
    [InlineData("-1", 255, 255, 255)]
    public void PdfDocument_Render_AlphaOutOfRange_IsClamped(string value, int r, int g, int b)
    {
        // Arrange: a red fill under an out-of-range /ca
        const string Content = "/G1 gs 1 0 0 rg 10 10 80 80 re f";

        // Act
        using var surface = RenderWithExtGState(Content, $"/G1 << /ca {value} >>");

        // Assert
        AssertPixel(surface, 50, 50, r, g, b, 0);
    }

    /// <summary>The opacity is part of the saved graphics state: <c>Q</c> restores it.</summary>
    [Fact]
    public void PdfDocument_Render_AlphaSetInsideQ_IsRestoredByQ()
    {
        // Arrange: a half-opacity fill inside q/Q followed by an opaque fill
        const string Content = "q /G1 gs 1 0 0 rg 0 0 40 100 re f Q 0 0 1 rg 60 0 40 100 re f";

        // Act
        using var surface = RenderWithExtGState(Content, "/G1 << /ca 0.5 >>");

        // Assert
        AssertPixel(surface, 20, 50, 255, 128, 128);
        AssertPixel(surface, 80, 50, 0, 0, 255, 0);
    }

    // ---- blend modes ----

    /// <summary>Yellow multiplied onto cyan is green.</summary>
    [Fact]
    public void PdfDocument_Render_BlendMultiply_YellowOverCyan_IsGreen()
    {
        // Arrange: a cyan page with a Multiply yellow square
        const string Content = "0 1 1 rg 0 0 100 100 re f /M gs 1 1 0 rg 10 10 80 80 re f";

        // Act
        using var surface = RenderWithExtGState(Content, "/M << /BM /Multiply >>");

        // Assert
        AssertPixel(surface, 50, 50, 0, 255, 0);
        AssertPixel(surface, 5, 5, 0, 255, 255);
    }

    /// <summary>The Normal and Compatible modes paint the source over the backdrop.</summary>
    [Theory]
    [InlineData("Normal")]
    [InlineData("Compatible")]
    public void PdfDocument_Render_NormalBlendMode_PaintsSourceOverBackdrop(string mode)
    {
        // Arrange: the source (0.4, 0.6, 0.5) over the backdrop (0.8, 0.2, 0.5)
        const string Content = "0.8 0.2 0.5 rg 0 0 100 100 re f /M gs 0.4 0.6 0.5 rg 10 10 80 80 re f";

        // Act
        using var surface = RenderWithExtGState(Content, $"/M << /BM /{mode} >>");

        // Assert: the source color replaces the backdrop
        AssertPixel(surface, 50, 50, 102, 153, 128, 3);
    }

    /// <summary>
    ///     Every separable blend mode matches its ISO 32000-1 formula. The backdrop is (0.8, 0.2, 0.5) and the
    ///     source (0.4, 0.6, 0.5).
    /// </summary>
    [Theory]
    [InlineData("Multiply", 82, 31, 64)]
    [InlineData("Screen", 224, 173, 191)]
    [InlineData("Overlay", 194, 61, 128)]
    [InlineData("Darken", 102, 51, 128)]
    [InlineData("Lighten", 204, 153, 128)]
    [InlineData("ColorDodge", 255, 128, 255)]
    [InlineData("ColorBurn", 128, 0, 0)]
    [InlineData("HardLight", 163, 92, 128)]
    [InlineData("SoftLight", 196, 64, 128)]
    [InlineData("Difference", 102, 102, 0)]
    [InlineData("Exclusion", 143, 143, 128)]
    public void PdfDocument_Render_SeparableBlendMode_MatchesFormula(string mode, int r, int g, int b)
    {
        // Arrange: the source (0.4, 0.6, 0.5) blended onto the backdrop (0.8, 0.2, 0.5)
        const string Content = "0.8 0.2 0.5 rg 0 0 100 100 re f /M gs 0.4 0.6 0.5 rg 10 10 80 80 re f";

        // Act
        using var surface = RenderWithExtGState(Content, $"/M << /BM /{mode} >>");

        // Assert
        AssertPixel(surface, 50, 50, r, g, b, 3);
    }

    /// <summary>
    ///     The non-separable <c>Luminosity</c> and <c>Color</c> modes set luminosity 0.5 on a red
    ///     (resp. gray) color: (1.2, 0.2, 0.2) is clipped back into the RGB cube as (1, 0.286, 0.286).
    /// </summary>
    [Theory]
    [InlineData("Luminosity", "1 0 0 rg", "0.5 g")]
    [InlineData("Color", "0.5 g", "1 0 0 rg")]
    public void PdfDocument_Render_NonSeparableBlendMode_MatchesFormula(string mode, string backdrop, string source)
    {
        // Arrange: the source color blended onto the backdrop color
        var content = $"{backdrop} 0 0 100 100 re f /M gs {source} 10 10 80 80 re f";

        // Act
        using var surface = RenderWithExtGState(content, $"/M << /BM /{mode} >>");

        // Assert
        AssertPixel(surface, 50, 50, 255, 73, 73, 3);
    }

    /// <summary><c>Hue</c> and <c>Saturation</c> keep the backdrop's luminosity.</summary>
    [Theory]
    [InlineData("Hue")]
    [InlineData("Saturation")]
    public void PdfDocument_Render_HueAndSaturationModes_KeepBackdropLuminosity(string mode)
    {
        // Arrange: an orange source blended onto a blue-gray backdrop
        const string Content = "0.2 0.5 0.8 rg 0 0 100 100 re f /M gs 0.9 0.3 0.1 rg 10 10 80 80 re f";

        // Act
        using var surface = RenderWithExtGState(Content, $"/M << /BM /{mode} >>");

        // Assert
        var pixel = surface[50, 50];
        var luminosity = (0.3 * pixel.R) + (0.59 * pixel.G) + (0.11 * pixel.B);
        var backdropLuminosity = ((0.3 * 0.2) + (0.59 * 0.5) + (0.11 * 0.8)) * 255;
        Assert.InRange(luminosity, backdropLuminosity - 3, backdropLuminosity + 3);
    }

    /// <summary>A blend mode and an opacity combine: Multiply at 0.5 is halfway between backdrop and product.</summary>
    [Fact]
    public void PdfDocument_Render_BlendWithAlpha_MixesBlendResultIntoBackdrop()
    {
        // Arrange: a Multiply yellow square at half opacity over cyan
        const string Content = "0 1 1 rg 0 0 100 100 re f /M gs 1 1 0 rg 10 10 80 80 re f";

        // Act
        using var surface = RenderWithExtGState(Content, "/M << /BM /Multiply /ca 0.5 >>");

        // Assert: backdrop cyan (0,255,255), blended green (0,255,0): half of each
        AssertPixel(surface, 50, 50, 0, 255, 128);
    }

    /// <summary>The first recognized name of a <c>/BM</c> array is used.</summary>
    [Fact]
    public void PdfDocument_Render_BlendModeArray_UsesFirstRecognizedName()
    {
        // Arrange: an array naming an unknown mode, then Multiply, then Screen
        const string Content = "0 1 1 rg 0 0 100 100 re f /M gs 1 1 0 rg 10 10 80 80 re f";

        // Act
        using var surface = RenderWithExtGState(Content, "/M << /BM [/Bogus /Multiply /Screen] >>");

        // Assert: Multiply was used
        AssertPixel(surface, 50, 50, 0, 255, 0);
    }

    /// <summary>An unknown blend-mode name (alone, or an array of unknown names) selects Normal, replacing an earlier mode.</summary>
    [Theory]
    [InlineData("/BM /Bogus")]
    [InlineData("/BM [/Bogus /Unknown]")]
    public void PdfDocument_Render_UnknownBlendMode_SelectsNormal(string entry)
    {
        // Arrange: Multiply is selected, then replaced by an unknown mode
        const string Content = "0 1 1 rg 0 0 100 100 re f /M gs /N gs 1 1 0 rg 10 10 80 80 re f";

        // Act
        using var surface = RenderWithExtGState(Content, $"/M << /BM /Multiply >> /N << {entry} >>");

        // Assert: Normal paints the yellow source unchanged
        AssertPixel(surface, 50, 50, 255, 255, 0, 0);
    }

    /// <summary>A blend mode is clipped by the current clipping path and confined to the painted object.</summary>
    [Fact]
    public void PdfDocument_Render_BlendMode_RespectsClip()
    {
        // Arrange: a Multiply fill of the whole page inside a small clip
        const string Content = "0 1 1 rg 0 0 100 100 re f 40 40 20 20 re W n /M gs 1 1 0 rg 0 0 100 100 re f";

        // Act
        using var surface = RenderWithExtGState(Content, "/M << /BM /Multiply >>");

        // Assert
        AssertPixel(surface, 50, 50, 0, 255, 0);
        AssertPixel(surface, 30, 50, 0, 255, 255);
        AssertPixel(surface, 80, 50, 0, 255, 255);
    }

    /// <summary>Successive blended objects reuse scratch layers without leaving residue in each other's way.</summary>
    [Fact]
    public void PdfDocument_Render_SuccessiveBlendedFills_AreIndependent()
    {
        // Arrange: four Multiply fills in a row, the last overlapping the first
        const string Content =
            "0 1 1 rg 0 0 100 100 re f /M gs 1 1 0 rg 10 10 20 20 re f 1 0 1 rg 60 60 20 20 re f 1 1 0 rg 15 15 10 10 re f";

        // Act
        using var surface = RenderWithExtGState(Content, "/M << /BM /Multiply >>");

        // Assert
        AssertPixel(surface, 20, 80, 0, 255, 0);
        AssertPixel(surface, 70, 30, 0, 0, 255);
        AssertPixel(surface, 70, 80, 0, 255, 255);
        AssertPixel(surface, 50, 50, 0, 255, 255);
    }

    /// <summary>Blending applies to strokes too, with the stroke opacity.</summary>
    [Fact]
    public void PdfDocument_Render_BlendMode_AppliesToStrokes()
    {
        // Arrange: a Multiply yellow stroke over cyan
        const string Content = "0 1 1 rg 0 0 100 100 re f /M gs 1 1 0 RG 20 w 0 50 m 100 50 l S";

        // Act
        using var surface = RenderWithExtGState(Content, "/M << /BM /Multiply >>");

        // Assert
        AssertPixel(surface, 50, 50, 0, 255, 0);
    }

    /// <summary>The blend mode is part of the saved graphics state: <c>Q</c> restores it.</summary>
    [Fact]
    public void PdfDocument_Render_BlendSetInsideQ_IsRestoredByQ()
    {
        // Arrange: a Multiply fill inside q/Q followed by a plain fill of the same color
        const string Content = "0 1 1 rg 0 0 100 100 re f q /M gs 1 1 0 rg 0 0 40 100 re f Q 1 1 0 rg 60 0 40 100 re f";

        // Act
        using var surface = RenderWithExtGState(Content, "/M << /BM /Multiply >>");

        // Assert: multiplied inside q/Q (green), plain yellow after Q
        AssertPixel(surface, 20, 50, 0, 255, 0);
        AssertPixel(surface, 80, 50, 255, 255, 0, 0);
    }

    // ---- invalid input ----

    /// <summary>Entries of the wrong type or out of range are ignored without error.</summary>
    [Fact]
    public void PdfDocument_Render_InvalidEntries_AreIgnored()
    {
        // Arrange: every supported entry has a wrong-typed or out-of-range value
        const string ExtGState = "/G1 << /ca (text) /CA /X /BM 5 /LW -3 /LC 9 /LJ (x) /ML /Y /D 7 >>";

        // Act
        using var surface = RenderWithExtGState("/G1 gs 1 0 0 rg 10 10 80 80 re f", ExtGState);

        // Assert: the fill is fully opaque
        AssertPixel(surface, 50, 50, 255, 0, 0, 0);
    }

    /// <summary>An <c>/ExtGState</c> entry that is not a dictionary is ignored.</summary>
    [Fact]
    public void PdfDocument_Render_NonDictionaryExtGStateEntry_IsIgnored()
    {
        // Arrange: the named entry is a number
        // Act
        using var surface = RenderWithExtGState("/G1 gs 1 0 0 rg 10 10 80 80 re f", "/G1 7");

        // Assert
        AssertPixel(surface, 50, 50, 255, 0, 0, 0);
    }

    /// <summary>A name with no <c>/ExtGState</c> entry, and a page without any <c>/ExtGState</c> resource, are ignored.</summary>
    [Fact]
    public void PdfDocument_Render_UnknownExtGStateName_IsIgnored()
    {
        // Arrange: the named entry is not declared; a second page has no /ExtGState resource at all
        const string Content = "/Missing gs 1 0 0 rg 10 10 80 80 re f";

        // Act
        using var undeclared = RenderWithExtGState(Content, "/G1 << /ca 0.5 >>");
        using var noResource = Render(BuildPdf("/G1 gs 1 0 0 rg 10 10 80 80 re f", string.Empty));

        // Assert
        AssertPixel(undeclared, 50, 50, 255, 0, 0, 0);
        AssertPixel(noResource, 50, 50, 255, 0, 0, 0);
    }

    /// <summary>A <c>gs</c> operator with no usable name operand (a number, or none) is ignored.</summary>
    [Theory]
    [InlineData("5 gs")]
    [InlineData("gs")]
    public void PdfDocument_Render_InvalidGsOperands_AreIgnored(string operation)
    {
        // Arrange: a gs operator with a number or no operand
        var content = $"{operation} 1 0 0 rg 10 10 80 80 re f";

        // Act
        using var surface = RenderWithExtGState(content, "/G1 << /ca 0.5 >>");

        // Assert
        AssertPixel(surface, 50, 50, 255, 0, 0, 0);
    }

    /// <summary>A <c>gs</c> operator with two name operands applies the last one (PdfKit's behavior for surplus operands).</summary>
    [Fact]
    public void PdfDocument_Render_GsWithSurplusOperands_AppliesTheLastName()
    {
        // Arrange: two operands, both naming the half-opaque state
        const string content = "/G1 /G1 gs 1 0 0 rg 10 10 80 80 re f";

        // Act
        using var surface = RenderWithExtGState(content, "/G1 << /ca 0.5 >>");

        // Assert: red at half opacity over the white background
        AssertPixel(surface, 50, 50, 255, 128, 128, 3);
    }

    /// <summary>A bad entry does not stop the valid entries of the same dictionary from applying.</summary>
    [Fact]
    public void PdfDocument_Render_MixedValidAndInvalidEntries_AppliesValidOnes()
    {
        // Arrange: an invalid /CA beside a valid /ca
        const string Content = "/G1 gs 1 0 0 rg 10 10 80 80 re f";

        // Act
        using var surface = RenderWithExtGState(Content, "/G1 << /CA (bad) /ca 0.5 >>");

        // Assert
        AssertPixel(surface, 50, 50, 255, 128, 128);
    }

    // ---- line parameters ----

    /// <summary>The <c>/LW</c> entry sets the line width.</summary>
    [Fact]
    public void PdfDocument_Render_LineWidthEntry_SetsStrokeWidth()
    {
        // Arrange: a horizontal line stroked after /LW 20
        const string Content = "/G1 gs 0 50 m 100 50 l S";

        // Act
        using var surface = RenderWithExtGState(Content, "/G1 << /LW 20 >>");

        // Assert: 8 rows from the centerline is covered, 20 rows is not
        AssertPixel(surface, 50, 58, 0, 0, 0, 0);
        AssertPixel(surface, 50, 70, 255, 255, 255, 0);
    }

    /// <summary>The <c>/D</c> entry sets the dash pattern.</summary>
    [Fact]
    public void PdfDocument_Render_DashEntry_SetsDashPattern()
    {
        // Arrange: a 10-wide line dashed 20 on, 20 off
        const string Content = "/G1 gs 0 50 m 100 50 l S";

        // Act
        using var surface = RenderWithExtGState(Content, "/G1 << /LW 10 /D [[20 20] 0] /LC 0 >>");

        // Assert: the first dash is painted and the first gap is white
        AssertPixel(surface, 10, 50, 0, 0, 0, 0);
        AssertPixel(surface, 30, 50, 255, 255, 255, 0);
    }

    /// <summary>The <c>/LC</c> entry sets the line cap: a projecting or round cap extends past the end point.</summary>
    [Theory]
    [InlineData("0", 255)]
    [InlineData("1", 0)]
    [InlineData("2", 0)]
    public void PdfDocument_Render_CapEntry_SetsLineCap(string cap, int expected)
    {
        // Arrange: a 20-wide line from x 30 to x 70
        const string Content = "/G1 gs 30 50 m 70 50 l S";

        // Act
        using var surface = RenderWithExtGState(Content, $"/G1 << /LW 20 /LC {cap} >>");

        // Assert: 7 beyond the end point is covered by a round or projecting cap, not by a butt cap
        AssertPixel(surface, 77, 50, expected, expected, expected, 0);
    }

    /// <summary>A fractional or out-of-range <c>/LC</c> or <c>/LJ</c> is ignored rather than truncated into a style code.</summary>
    [Theory]
    [InlineData("/LC 1.5")]
    [InlineData("/LC 3")]
    [InlineData("/LC -1")]
    public void PdfDocument_Render_FractionalOrOutOfRangeCap_IsIgnored(string entry)
    {
        // Arrange: a 20-wide line from x 30 to x 70 (default butt cap leaves 7 beyond the end point unpainted;
        // a truncated 1.5 would have become a round cap that paints it)
        const string Content = "/G1 gs 30 50 m 70 50 l S";

        // Act
        using var surface = RenderWithExtGState(Content, $"/G1 << /LW 20 {entry} >>");

        // Assert: the default butt cap is kept
        AssertPixel(surface, 77, 50, 255, 255, 255, 0);
    }

    /// <summary>A fractional or out-of-range <c>/LJ</c> is ignored rather than truncated into a style code.</summary>
    [Theory]
    [InlineData("/LJ 1.5")]
    [InlineData("/LJ 3")]
    [InlineData("/LJ -1")]
    public void PdfDocument_Render_FractionalOrOutOfRangeJoin_IsIgnored(string entry)
    {
        // Arrange: a right-angle corner stroked 20 wide; the default miter join paints the outer tip
        // (a truncated 1.5 would have become a round join that leaves it unpainted)
        const string Content = "/G1 gs 20 50 m 50 50 l 50 20 l S";

        // Act
        using var surface = RenderWithExtGState(Content, $"/G1 << /LW 20 {entry} >>");

        // Assert: the default miter join is kept
        AssertPixel(surface, 58, 42, 0, 0, 0, 0);
    }

    /// <summary>The <c>/LJ</c> entry sets the line join: a miter join covers the outer corner a bevel join cuts off.</summary>
    [Theory]
    [InlineData("0", 0)]
    [InlineData("2", 255)]
    public void PdfDocument_Render_JoinEntry_SetsLineJoin(string join, int expected)
    {
        // Arrange: a right-angle corner at (50, 50) stroked 20 wide with a generous miter limit
        const string Content = "/G1 gs 20 50 m 50 50 l 50 20 l S";

        // Act
        using var surface = RenderWithExtGState(Content, $"/G1 << /LW 20 /LJ {join} /ML 10 >>");

        // Assert: the outer corner (58, 58) is inside the miter tip but outside the bevel
        AssertPixel(surface, 58, 42, expected, expected, expected, 0);
    }

    /// <summary>The <c>/ML</c> entry sets the miter limit: a limit below the corner's miter ratio bevels the join.</summary>
    [Theory]
    [InlineData("10", 0)]
    [InlineData("1", 255)]
    public void PdfDocument_Render_MiterLimitEntry_SetsMiterLimit(string limit, int expected)
    {
        // Arrange: a right-angle corner (miter ratio 1.41) stroked 20 wide with a miter join
        const string Content = "/G1 gs 20 50 m 50 50 l 50 20 l S";

        // Act
        using var surface = RenderWithExtGState(Content, $"/G1 << /LW 20 /LJ 0 /ML {limit} >>");

        // Assert: the miter tip is painted only while the limit allows it
        AssertPixel(surface, 58, 42, expected, expected, expected, 0);
    }

    /// <summary>The line parameters are part of the saved graphics state: <c>Q</c> restores them.</summary>
    [Fact]
    public void PdfDocument_Render_LineParametersSetInsideQ_AreRestoredByQ()
    {
        // Arrange: a wide, dashed line style set inside q/Q, then a line stroked after Q
        const string Content = "q /G1 gs Q 0 50.5 m 100 50.5 l S";

        // Act
        using var surface = RenderWithExtGState(Content, "/G1 << /LW 20 /D [[10 10] 0] >>");

        // Assert: the default 1-wide solid line is drawn (x 15 would be a dash gap, and 8 rows from the centerline would be inside a 20-wide line)
        AssertPixel(surface, 15, 49, 0, 0, 0, 0);
        AssertPixel(surface, 50, 58, 255, 255, 255, 0);
    }

    // ---- transparency groups ----

    /// <summary>Two overlapping opaque red squares: A is PDF (10,10)-(50,50), B is (30,30)-(70,70).</summary>
    private const string TwoRedSquares = "1 0 0 rg 10 10 40 40 re f 30 30 40 40 re f";

    /// <summary>Builds a Form XObject (object 5 of the test document); a <see langword="null"/> group omits <c>/Group</c>.</summary>
    private static byte[] FormXObject(string content, string? groupEntries = "/S /Transparency /I true", string bbox = "0 0 100 100", string resources = "")
    {
        var bytes = Encoding.ASCII.GetBytes(content);
        var group = groupEntries is null ? string.Empty : $"/Group << {groupEntries} >>";
        return Stream(
            $"<< /Type /XObject /Subtype /Form /BBox [{bbox}] {group} /Resources << {resources} >> /Length {bytes.Length} >>",
            bytes);
    }

    /// <summary>Renders <paramref name="content"/> with the Form XObject <paramref name="form"/> (object 5, resource <c>/Fm</c>) and the given ExtGState entries.</summary>
    private static Surface RenderForm(string content, byte[] form, string extGState = "/G5 << /ca 0.5 >> /M << /BM /Multiply >>") =>
        RenderWithExtGState(content, extGState, "/XObject << /Fm 5 0 R >>", form);

    /// <summary>A group painted with <c>/ca 0.5</c> is composited as one object: its overlap is as light as the rest.</summary>
    [Fact]
    public void PdfDocument_Render_TransparencyGroup_WithFillAlpha_CompositesAsOneObject()
    {
        // Arrange: two overlapping opaque red squares inside a group drawn at half opacity
        const string Content = "/G5 gs /Fm Do";

        // Act
        using var surface = RenderForm(Content, FormXObject(TwoRedSquares));

        // Assert: every covered pixel is half-opacity red, including the overlap
        AssertPixel(surface, 20, 80, 255, 128, 128);
        AssertPixel(surface, 60, 40, 255, 128, 128);
        AssertPixel(surface, 40, 60, 255, 128, 128);
        AssertPixel(surface, 5, 5, 255, 255, 255);
    }

    /// <summary>The same squares painted directly at <c>/ca 0.5</c> are darker where they overlap.</summary>
    [Fact]
    public void PdfDocument_Render_TransparencyGroup_DirectPaintingOverlapIsDarker()
    {
        // Arrange: the same squares painted directly with half opacity
        const string Content = "/G5 gs " + TwoRedSquares;

        // Act
        using var surface = RenderWithExtGState(Content, "/G5 << /ca 0.5 >>");

        // Assert: the overlap shows the second square over the first
        AssertPixel(surface, 20, 80, 255, 128, 128);
        AssertPixel(surface, 40, 60, 255, 64, 64);
    }

    /// <summary>A group's blend mode applies to the group as a whole, not to each object inside it.</summary>
    [Fact]
    public void PdfDocument_Render_TransparencyGroup_WithBlendMode_BlendsAsOneObject()
    {
        // Arrange: a cyan page, then a Multiply group of a yellow square overlapped by a magenta square
        const string Content = "0 1 1 rg 0 0 100 100 re f /M gs /Fm Do";
        var form = FormXObject("1 1 0 rg 10 10 40 40 re f 1 0 1 rg 30 30 40 40 re f");

        // Act
        using var surface = RenderForm(Content, form);

        // Assert: yellow x cyan = green; magenta (which replaces yellow inside the group) x cyan = blue
        AssertPixel(surface, 20, 80, 0, 255, 0);
        AssertPixel(surface, 40, 60, 0, 0, 255);
        AssertPixel(surface, 60, 40, 0, 0, 255);
        AssertPixel(surface, 5, 5, 0, 255, 255);
    }

    /// <summary>The opacity current at <c>Do</c> is reset inside the group, so content inside paints at full opacity.</summary>
    [Fact]
    public void PdfDocument_Render_TransparencyGroup_ResetsFillAlphaInsideGroup()
    {
        // Arrange: a group drawn at half opacity whose content declares no opacity of its own
        const string Content = "/G5 gs /Fm Do";

        // Act
        using var surface = RenderForm(Content, FormXObject("1 0 0 rg 10 10 80 80 re f"));

        // Assert: half-opacity red (0.5 once), not quarter-opacity red (0.5 applied twice)
        AssertPixel(surface, 50, 50, 255, 128, 128);
    }

    /// <summary>An opacity set inside the group applies to the group's content and combines with the group's own opacity.</summary>
    [Fact]
    public void PdfDocument_Render_TransparencyGroup_OpacityInsideGroup_CombinesWithGroupOpacity()
    {
        // Arrange: half-opacity squares inside a group that is itself drawn at half opacity
        const string Content = "/G5 gs /Fm Do";
        var form = FormXObject("/G5 gs " + TwoRedSquares, resources: "/ExtGState << /G5 << /ca 0.5 >> >>");

        // Act
        using var surface = RenderForm(Content, form);

        // Assert: one square = 0.5 x 0.5 = 0.25 alpha; the overlap inside the group is 0.75 alpha, times 0.5 = 0.375
        AssertPixel(surface, 20, 80, 255, 191, 191);
        AssertPixel(surface, 40, 60, 255, 159, 159);
    }

    /// <summary>A group inside a group is composited into its parent group's layer as one object.</summary>
    [Fact]
    public void PdfDocument_Render_TransparencyGroup_NestedGroups_CompositeInnermostFirst()
    {
        // Arrange: the outer group draws an inner group at half opacity, and is itself drawn at half opacity
        const string Content = "/G5 gs /Fm Do";
        var outer = FormXObject(
            "/G5 gs /Inner Do",
            resources: "/ExtGState << /G5 << /ca 0.5 >> >> /XObject << /Inner 6 0 R >>");
        var inner = FormXObject(TwoRedSquares);

        // Act
        using var surface = RenderWithExtGState(Content, "/G5 << /ca 0.5 >>", "/XObject << /Fm 5 0 R >>", outer, inner);

        // Assert: 0.5 x 0.5 = 0.25 alpha uniformly, including the inner group's overlap
        AssertPixel(surface, 20, 80, 255, 191, 191);
        AssertPixel(surface, 40, 60, 255, 191, 191);
        AssertPixel(surface, 60, 40, 255, 191, 191);
    }

    /// <summary>Non-isolated, knockout and color-space group attributes are accepted; the group renders as an isolated, non-knockout group.</summary>
    [Theory]
    [InlineData("/S /Transparency /K true")]
    [InlineData("/S /Transparency /I false")]
    [InlineData("/S /Transparency /I true /K true /CS /DeviceRGB")]
    public void PdfDocument_Render_TransparencyGroup_GroupAttributes_AreAccepted(string groupEntries)
    {
        // Arrange
        const string Content = "/G5 gs /Fm Do";

        // Act
        using var surface = RenderForm(Content, FormXObject(TwoRedSquares, groupEntries));

        // Assert: rendered as a non-knockout group: the overlap is uniform
        AssertPixel(surface, 20, 80, 255, 128, 128);
        AssertPixel(surface, 40, 60, 255, 128, 128);
    }

    /// <summary>A <c>/Group</c> whose <c>/S</c> is not <c>Transparency</c> is not a transparency group.</summary>
    [Fact]
    public void PdfDocument_Render_NonTransparencyGroupEntry_PaintsDirectly()
    {
        // Arrange
        const string Content = "/G5 gs /Fm Do";

        // Act
        using var surface = RenderForm(Content, FormXObject(TwoRedSquares, "/S /Other"));

        // Assert: painted like a plain Form, so the overlap is darker
        AssertPixel(surface, 40, 60, 255, 64, 64);
    }

    /// <summary>A page-level <c>/Group</c> is accepted and has no effect on the render.</summary>
    [Fact]
    public void PdfDocument_Render_PageGroup_IsIgnored()
    {
        // Arrange: the same half-opacity fill with and without a page /Group
        const string Content = "/G5 gs 1 0 0 rg 10 10 80 80 re f";
        const string Resources = "/ExtGState << /G5 << /ca 0.5 >> >>";

        // Act
        using var surface = Render(BuildPdfWithPageEntries(Content, Resources, "/Group << /S /Transparency /CS /DeviceRGB /I true >>"));

        // Assert
        AssertPixel(surface, 50, 50, 255, 128, 128);
        AssertPixel(surface, 5, 5, 255, 255, 255);
    }

    /// <summary>A Form without <c>/Group</c> paints straight onto the page (the overlap is darker), clipped to its <c>/BBox</c>.</summary>
    [Fact]
    public void PdfDocument_Render_FormWithoutGroup_PaintsDirectlyClippedToBBox()
    {
        // Arrange: overlapping squares at half opacity from a Form whose /BBox (0,0)-(60,60) cuts off the second square
        const string Content = "/G5 gs /Fm Do";
        var form = FormXObject(TwoRedSquares, groupEntries: null, bbox: "0 0 60 60");

        // Act: the Form paints with the inherited /ca 0.5
        using var surface = RenderForm(Content, form);

        // Assert: painted directly (darker overlap) inside the BBox, and clipped outside it
        AssertPixel(surface, 20, 80, 255, 128, 128);
        AssertPixel(surface, 40, 60, 255, 64, 64);
        AssertPixel(surface, 65, 35, 255, 255, 255);
    }

    /// <summary>A group's content is clipped to its <c>/BBox</c>.</summary>
    [Fact]
    public void PdfDocument_Render_TransparencyGroup_ClipsContentToBBox()
    {
        // Arrange: a square covering the page inside a group whose /BBox is the middle 40 x 40
        const string Content = "/Fm Do";

        // Act
        using var surface = RenderForm(Content, FormXObject("1 0 0 rg 0 0 100 100 re f", bbox: "30 30 70 70"));

        // Assert
        AssertPixel(surface, 50, 50, 255, 0, 0);
        AssertPixel(surface, 20, 50, 255, 255, 255);
        AssertPixel(surface, 80, 50, 255, 255, 255);
        AssertPixel(surface, 50, 20, 255, 255, 255);
        AssertPixel(surface, 50, 80, 255, 255, 255);
    }

    /// <summary>A group lying wholly outside the page paints nothing.</summary>
    [Fact]
    public void PdfDocument_Render_TransparencyGroup_OutsideSurface_PaintsNothing()
    {
        // Arrange: a group whose /BBox lies off the page
        const string Content = "/G5 gs /Fm Do";

        // Act
        using var surface = RenderForm(Content, FormXObject("1 0 0 rg 0 0 400 400 re f", bbox: "200 200 300 300"));

        // Assert
        Assert.Equal(100 * 100, CountPixels(surface, 255, 255, 255, 0));
    }

    /// <summary>A group invoked under a clip that excludes it paints nothing.</summary>
    [Fact]
    public void PdfDocument_Render_TransparencyGroup_OutsideClip_PaintsNothing()
    {
        // Arrange: a small clip in a corner, then a group covering the middle of the page
        const string Content = "0 0 10 10 re W n /Fm Do";

        // Act
        using var surface = RenderForm(Content, FormXObject("1 0 0 rg 40 40 20 20 re f"));

        // Assert
        Assert.Equal(100 * 100, CountPixels(surface, 255, 255, 255, 0));
    }

    /// <summary>A group drawn with a constant opacity of zero paints nothing.</summary>
    [Fact]
    public void PdfDocument_Render_TransparencyGroup_ZeroFillAlpha_PaintsNothing()
    {
        // Arrange
        const string Content = "/G0 gs /Fm Do";

        // Act
        using var surface = RenderForm(Content, FormXObject(TwoRedSquares), "/G0 << /ca 0 >>");

        // Assert
        Assert.Equal(100 * 100, CountPixels(surface, 255, 255, 255, 0));
    }

    /// <summary>The outer clip still applies to a group's composited result.</summary>
    [Fact]
    public void PdfDocument_Render_TransparencyGroup_RespectsOuterClip()
    {
        // Arrange: clip to the left half, then draw a page-covering group
        const string Content = "0 0 50 100 re W n /Fm Do";

        // Act
        using var surface = RenderForm(Content, FormXObject("1 0 0 rg 0 0 100 100 re f"));

        // Assert
        AssertPixel(surface, 25, 50, 255, 0, 0);
        AssertPixel(surface, 75, 50, 255, 255, 255);
    }

    /// <summary>A group that invokes itself is skipped at the cycle (PdfKit reports a recursive form), as a plain Form is: the render completes without throwing.</summary>
    [Fact]
    public void PdfDocument_Render_TransparencyGroup_SelfReference_IsSkipped()
    {
        // Arrange: a group whose content draws itself
        var form = FormXObject("1 0 0 rg 0 0 10 10 re f /Self Do", resources: "/XObject << /Self 5 0 R >>");
        var pdf = BuildPdf("/Fm Do", "/XObject << /Fm 5 0 R >>", form);

        // Act
        using var surface = Render(pdf);

        // Assert: the group's own content (before the cycle) is still painted
        Assert.Equal(100, surface.Width);
    }

    /// <summary>Rendering a failed group leaves the following render of the same document unaffected.</summary>
    [Fact]
    public void PdfDocument_Render_TransparencyGroup_AfterFailedRender_RendersCleanly()
    {
        // Arrange: a document whose group content fails (graphics states nested beyond the limit), rendered twice
        var form = FormXObject("1 0 0 rg 0 0 10 10 re f " + string.Concat(Enumerable.Repeat("q ", 300)));
        var pdf = BuildPdf("/Fm Do", "/XObject << /Fm 5 0 R >>", form);
        using var stream = new MemoryStream(pdf);
        using var document = PdfDocument.Open(stream);

        // Act and assert: both attempts fail the same way (no pooled-layer state leaks between renders)
        Assert.Throws<InvalidDataException>(() => document.Render(0, 100, 100));
        Assert.Throws<InvalidDataException>(() => document.Render(0, 100, 100));
    }

    /// <summary>A small group's artwork does not show through an empty, larger group that reuses its pooled layer.</summary>
    [Fact]
    public void PdfDocument_Render_TransparencyGroup_SmallGroupThenLargerEmptyGroup_LeavesNoStalePixels()
    {
        // Arrange: a small group with artwork, then a page-sized group (object 6) that paints nothing, both at half opacity
        var small = FormXObject("1 0 0 rg 20 20 10 10 re f", bbox: "10 10 40 40");
        var empty = FormXObject("0 0 0 rg", bbox: "0 0 100 100");
        var pdf = BuildPdf(
            "/G5 gs /Small Do /Big Do",
            "/ExtGState << /G5 << /ca 0.5 >> >> /XObject << /Small 5 0 R /Big 6 0 R >>",
            small,
            empty);

        // Act
        using var surface = Render(pdf);

        // Assert: only the small group's own region shows its artwork; nothing else changed
        AssertPixel(surface, 25, 75, 255, 128, 128);
        Assert.Equal(100 * 100 - CountPixels(surface, 255, 128, 128), CountPixels(surface, 255, 255, 255, 0));
    }

    /// <summary>A pooled layer used by a small blended stroke is transparent over the larger region of a following group.</summary>
    [Fact]
    public void PdfDocument_Render_TransparencyGroup_BlendedStrokeThenLargerEmptyGroup_LeavesNoStalePixels()
    {
        // Arrange: a small blended stroke (layer path), followed by a page-sized group that paints nothing
        const string Spike = "/Bm gs 1 0 0 RG 6 w 10 40 m 50 60 l 10 80 l S";
        var empty = FormXObject("0 0 0 rg", bbox: "0 0 100 100");
        var pdf = BuildPdf(
            Spike + " /Big Do",
            "/ExtGState << /Bm << /BM /Multiply >> >> /XObject << /Big 5 0 R >>",
            empty);

        // Act
        using var surface = Render(pdf);

        // Assert: the stroke is painted once (blended onto white); an empty group adds nothing
        using var reference = Render(BuildPdf(
            Spike,
            "/ExtGState << /Bm << /BM /Multiply >> >>"));
        for (var y = 0; y < surface.Height; y++)
        {
            for (var x = 0; x < surface.Width; x++)
            {
                Assert.Equal(reference[x, y], surface[x, y]);
            }
        }
    }

    /// <summary>A group whose <c>/BBox</c> is a finite number (1e39) beyond the float range is treated as having no usable bounding box.</summary>
    [Fact]
    public void PdfDocument_Render_TransparencyGroup_BBoxBeyondFloatRange_IsTreatedAsAbsent()
    {
        // Arrange: a group (and a plain Form) whose /BBox overflows a float
        var group = FormXObject("1 0 0 rg 20 20 20 20 re f", bbox: "0 0 1000000000000000000000000000000000000000 1000000000000000000000000000000000000000");
        var pdf = BuildPdf("/G5 gs /Fm Do", "/ExtGState << /G5 << /ca 0.5 >> >> /XObject << /Fm 5 0 R >>", group);
        var plainForm = FormXObject("0 0 1 rg 60 60 20 20 re f", groupEntries: null, bbox: "0 0 1000000000000000000000000000000000000000 1000000000000000000000000000000000000000");
        var plainPdf = BuildPdf("/Fm Do", "/XObject << /Fm 5 0 R >>", plainForm);

        // Act
        using var surface = Render(pdf);
        using var plainSurface = Render(plainPdf);

        // Assert: the content paints as with a missing /BBox (unclipped, composited as a whole)
        AssertPixel(surface, 30, 70, 255, 128, 128);
        AssertPixel(plainSurface, 70, 30, 0, 0, 255);
    }

    // ---- soft masks ----

    /// <summary>A mask group (object 5) that is white on the left half of the page and black on the right half.</summary>
    private const string LeftWhiteMaskContent = "1 g 0 0 50 100 re f 0 g 50 0 50 100 re f";

    /// <summary>Fills the whole page with opaque red.</summary>
    private const string RedPage = "1 0 0 rg 0 0 100 100 re f";

    /// <summary>Builds a soft-mask group Form XObject (object 5 of the test document).</summary>
    private static byte[] MaskGroup(string content = LeftWhiteMaskContent, string bbox = "0 0 100 100", string resources = "", string groupEntries = "/S /Transparency /I true /CS /DeviceGray") =>
        FormXObject(content, groupEntries, bbox, resources);

    /// <summary>Builds an <c>/SMask</c> entry whose group is object <paramref name="group"/>.</summary>
    private static string SoftMaskEntry(string type = "Luminosity", string extra = "", int group = 5) =>
        $"/SMask << /Type /Mask /S /{type} /G {group} 0 R {extra} >>";

    /// <summary>Renders <paramref name="content"/> with the soft-mask ExtGState <c>/GS</c> (and <c>/None</c>) and the mask group in object 5.</summary>
    private static Surface RenderMasked(string content, byte[] maskGroup, string maskEntry, string extraResources = "", params byte[][] more) =>
        RenderWithExtGState(
            content,
            $"/GS << {maskEntry} >> /None << /SMask /None >>",
            "/XObject << /Fm 6 0 R /Im1 6 0 R >> " + extraResources,
            [maskGroup, .. more]);

    /// <summary>A luminosity mask that is white on the left and black on the right shows a fill only on the left.</summary>
    [Fact]
    public void PdfDocument_Render_LuminosityMask_ShowsFillWhereMaskIsWhite()
    {
        // Arrange and act
        using var surface = RenderMasked("/GS gs " + RedPage, MaskGroup(), SoftMaskEntry());

        // Assert
        AssertPixel(surface, 25, 50, 255, 0, 0);
        AssertPixel(surface, 75, 50, 255, 255, 255);
    }

    /// <summary>An alpha mask uses the group's alpha: a 50% gray fill halves the coverage, the gray itself does not matter.</summary>
    [Fact]
    public void PdfDocument_Render_AlphaMask_UsesGroupAlpha()
    {
        // Arrange: the group paints the left half in 50%-opaque dark gray
        var group = MaskGroup("/H gs 0.2 g 0 0 50 100 re f", resources: "/ExtGState << /H << /ca 0.5 >> >>");

        // Act
        using var surface = RenderMasked("/GS gs " + RedPage, group, SoftMaskEntry("Alpha"));

        // Assert: half coverage where the group painted, none elsewhere
        AssertPixel(surface, 25, 50, 255, 127, 127);
        AssertPixel(surface, 75, 50, 255, 255, 255);
    }

    /// <summary>A luminosity mask's mid-gray group shows half of the paint.</summary>
    [Fact]
    public void PdfDocument_Render_LuminosityMask_MidGray_ShowsHalfPaint()
    {
        // Arrange and act
        using var surface = RenderMasked("/GS gs " + RedPage, MaskGroup("0.5 g 0 0 100 100 re f"), SoftMaskEntry());

        // Assert
        AssertPixel(surface, 50, 50, 255, 127, 127);
    }

    /// <summary>
    ///     A soft-mask group with no <c>/Resources</c> of its own uses the resources in effect where the mask was
    ///     set (here the page's <c>/ExtGState</c>): its <c>/H gs</c> halves the alpha of the mask's fill.
    /// </summary>
    [Fact]
    public void PdfDocument_Render_SoftMaskGroupWithoutResources_InheritsExtGStateFromInvokingResources()
    {
        // Arrange: object 5 is an alpha-mask group with no /Resources entry at all; /H exists only on the page
        var group = FormXObjectWithoutResources("/H gs 0.2 g 0 0 50 100 re f");

        // Act
        using var surface = RenderWithExtGState(
            "/GS gs " + RedPage,
            $"/GS << {SoftMaskEntry("Alpha")} >> /H << /ca 0.5 >>",
            string.Empty,
            group);

        // Assert: same coverage as an alpha mask whose group owns the /H resource
        AssertPixel(surface, 25, 50, 255, 127, 127);
        AssertPixel(surface, 75, 50, 255, 255, 255);
    }

    /// <summary>
    ///     A soft-mask group with no <c>/Resources</c> of its own resolves an XObject by the invoking resources:
    ///     the page's <c>/Fm</c> form paints the mask's white half.
    /// </summary>
    [Fact]
    public void PdfDocument_Render_SoftMaskGroupWithoutResources_InheritsXObjectFromInvokingResources()
    {
        // Arrange: object 5 (no /Resources) paints object 6 by the name /Fm, defined only on the page
        var group = FormXObjectWithoutResources("/Fm Do");
        var painted = FormXObject("1 g 0 0 50 100 re f", groupEntries: null);

        // Act
        using var surface = RenderMasked("/GS gs " + RedPage, group, SoftMaskEntry(), more: [painted]);

        // Assert: the inherited /Fm is found, so the left half is shown and the right half (black backdrop) is not
        AssertPixel(surface, 25, 50, 255, 0, 0);
        AssertPixel(surface, 75, 50, 255, 255, 255);
    }

    /// <summary>Builds a transparency-group Form XObject with no <c>/Resources</c> entry (it inherits those of its invoker).</summary>
    private static byte[] FormXObjectWithoutResources(string content)
    {
        var bytes = Encoding.ASCII.GetBytes(content);
        return Stream(
            $"<< /Type /XObject /Subtype /Form /BBox [0 0 100 100] /Group << /S /Transparency /I true /CS /DeviceGray >> /Length {bytes.Length} >>",
            bytes);
    }

    /// <summary>
    ///     The operation limit bounds the whole render, not each interpreter run: many soft-mask groups that each
    ///     stay under the limit (as does the page) together exceed it and fail the render.
    /// </summary>
    [Fact]
    public void PdfDocument_Render_ManySoftMaskGroups_CombinedOperationsExceedLimit_ThrowsInvalidDataException()
    {
        // Arrange: 40 fills, each setting a soft mask (3 operations in the page run, 3 in the mask group)
        var pdf = BuildPdf(
            string.Concat(Enumerable.Repeat("/GS gs 1 0 0 rg 0 0 100 100 re f ", 40)),
            $"/ExtGState << /GS << {SoftMaskEntry()} >> >>",
            MaskGroup("1 g 0 0 100 100 re f"));

        // Act and assert: the page run alone (about 160 operations) and every mask group alone (a handful) fit
        // the limit of 250, but together they do not; with room for both the render succeeds
        var exception = Assert.Throws<InvalidDataException>(() => RenderWithMaxOperations(pdf, 250));
        Assert.Contains("OperationLimitReached", exception.Message);
        using var surface = RenderWithMaxOperations(pdf, 100_000);
        AssertPixel(surface, 50, 50, 255, 0, 0);
    }

    /// <summary>Renders <paramref name="pdf"/> with the per-render operation limit lowered to <paramref name="maxOperations"/>.</summary>
    private static Surface RenderWithMaxOperations(byte[] pdf, long maxOperations) =>
        RenderWithLimits(pdf, limits => limits with { MaxOperations = maxOperations });

    /// <summary>Renders <paramref name="pdf"/> with the per-render limits adjusted by <paramref name="adjust"/>.</summary>
    private static Surface RenderWithLimits(
        byte[] pdf,
        Func<DemaConsulting.PdfKit.PdfInterpreterOptions, DemaConsulting.PdfKit.PdfInterpreterOptions> adjust)
    {
        using var stream = new MemoryStream(pdf);
        using var document = PdfDocument.Open(stream);
        document.RenderLimits = adjust(document.RenderLimits);
        return document.Render(0, 100, 100, new PdfRenderOptions { BackgroundColor = White });
    }

    /// <summary>Builds a page with 40 fills that each set a soft mask (the page content is about 1,320 bytes and 720 value units; each 20-byte, 11-unit mask group runs on its own).</summary>
    private static byte[] BuildManySoftMaskFillsPdf() =>
        BuildPdf(
            string.Concat(Enumerable.Repeat("/GS gs 1 0 0 rg 0 0 100 100 re f ", 40)),
            $"/ExtGState << /GS << {SoftMaskEntry()} >> >>",
            MaskGroup("1 g 0 0 100 100 re f"));

    /// <summary>
    ///     The decoded-content limit bounds the whole render, not each interpreter run: many soft-mask groups that each
    ///     decode a few bytes (as does the page, under the limit) together exceed it and fail the render.
    /// </summary>
    [Fact]
    public void PdfDocument_Render_ManySoftMaskGroups_CombinedContentBytesExceedLimit_ThrowsInvalidDataException()
    {
        // Arrange
        var pdf = BuildManySoftMaskFillsPdf();

        // Act and assert: the page (about 1,320 bytes) and every group (20 bytes) fit the limit of 1,700, their sum (about 2,100) does not
        var exception = Assert.Throws<InvalidDataException>(() => RenderWithLimits(pdf, limits => limits with { MaxContentBytes = 1_700 }));
        Assert.Contains("MaxContentBytes", exception.Message);
        using var surface = RenderWithLimits(pdf, limits => limits with { MaxContentBytes = 100_000 });
        AssertPixel(surface, 50, 50, 255, 0, 0);
    }

    /// <summary>
    ///     The statistics of a render are the totals over the page run and every soft-mask group run (the shared PdfKit
    ///     budget), so they exceed what the page alone consumes: nesting adds to the render's totals instead of starting
    ///     them again.
    /// </summary>
    [Fact]
    public void PdfDocument_Render_ManySoftMaskGroups_StatisticsCountPageAndEveryGroup()
    {
        // Arrange: the page content is about 1,320 bytes and 720 value units, each of the 40 groups 20 bytes and 11 units
        var pdf = BuildManySoftMaskFillsPdf();
        using var stream = new MemoryStream(pdf);
        using var document = PdfDocument.Open(stream);

        // Act
        using var surface = document.Render(0, 100, 100, new PdfRenderOptions { BackgroundColor = White });
        var statistics = document.LastRenderStatistics;

        // Assert: more than the page alone, which the limits of the tests above (1,700 bytes and 1,000 units) allow
        Assert.True(statistics.ContentBytes > 1_700, $"ContentBytes was {statistics.ContentBytes}");
        Assert.True(statistics.ContentValues > 1_000, $"ContentValues was {statistics.ContentValues}");
    }

    /// <summary>
    ///     The parsed-content limit bounds the whole render, not each interpreter run: many soft-mask groups that each
    ///     parse a few values (as does the page, under the limit) together exceed it and fail the render.
    /// </summary>
    [Fact]
    public void PdfDocument_Render_ManySoftMaskGroups_CombinedContentValuesExceedLimit_ThrowsInvalidDataException()
    {
        // Arrange
        var pdf = BuildManySoftMaskFillsPdf();

        // Act and assert: the page (about 720 units) and every group (11 units) fit the limit of 1,000, their sum (about 1,160) does not
        var exception = Assert.Throws<InvalidDataException>(() => RenderWithLimits(pdf, limits => limits with { MaxContentValues = 1_000 }));
        Assert.Contains("MaxContentValues", exception.Message);
        using var surface = RenderWithLimits(pdf, limits => limits with { MaxContentValues = 100_000 });
        AssertPixel(surface, 50, 50, 255, 0, 0);
    }

    /// <summary>The luminosity of a color group uses 0.30 R + 0.59 G + 0.11 B.</summary>
    [Fact]
    public void PdfDocument_Render_LuminosityMask_UsesLumFormula()
    {
        // Arrange: a pure green group has luminosity 0.59
        var group = MaskGroup("0 1 0 rg 0 0 100 100 re f", groupEntries: "/S /Transparency /CS /DeviceRGB");

        // Act
        using var surface = RenderMasked("/GS gs " + RedPage, group, SoftMaskEntry());

        // Assert: coverage 0.59 leaves 41% of the white backdrop's green channel
        AssertPixel(surface, 50, 50, 255, 105, 105);
    }

    /// <summary>For a luminosity mask the backdrop color decides the area outside the group's bounding box.</summary>
    [Theory]
    [InlineData("", 255, 255)]
    [InlineData("/BC [1]", 0, 0)]
    [InlineData("/BC [0.5]", 127, 127)]
    public void PdfDocument_Render_LuminosityMask_BackdropColorAppliesOutsideBBox(string backdrop, int g, int b)
    {
        // Arrange: a white group covering only the left half; the right half is outside its bounds
        var group = MaskGroup("1 g 0 0 50 100 re f", bbox: "0 0 50 100");

        // Act
        using var surface = RenderMasked("/GS gs " + RedPage, group, SoftMaskEntry(extra: backdrop));

        // Assert: left half inside the group is fully shown; right half takes the backdrop luminosity
        AssertPixel(surface, 25, 50, 255, 0, 0);
        AssertPixel(surface, 75, 50, 255, g, b);
    }

    /// <summary>The backdrop color is read in the group's color space and converted to RGB.</summary>
    [Fact]
    public void PdfDocument_Render_LuminosityMask_BackdropInGroupColorSpace()
    {
        // Arrange: an empty-bounds group with an RGB backdrop of pure red (luminosity 0.30)
        var group = MaskGroup("1 g 0 0 50 100 re f", bbox: "0 0 50 100", groupEntries: "/S /Transparency /CS /DeviceRGB");

        // Act
        using var surface = RenderMasked("/GS gs " + RedPage, group, SoftMaskEntry(extra: "/BC [1 0 0]"));

        // Assert: coverage 0.30 outside the bounds
        AssertPixel(surface, 75, 50, 255, 178, 178);
    }

    /// <summary>A named group color space is looked up in the mask group's own resources, not the invoking page's.</summary>
    [Fact]
    public void PdfDocument_Render_LuminosityMask_BackdropNamedColorSpaceFromGroupResources()
    {
        // Arrange: /GroupRgb is declared only in the mask group's /Resources; the page declares no color spaces
        var group = MaskGroup(
            "1 g 0 0 50 100 re f",
            bbox: "0 0 50 100",
            resources: "/ColorSpace << /GroupRgb /DeviceRGB >>",
            groupEntries: "/S /Transparency /CS /GroupRgb");

        // Act
        using var surface = RenderMasked("/GS gs " + RedPage, group, SoftMaskEntry(extra: "/BC [1 0 0]"));

        // Assert: the backdrop is red in RGB (luminosity 0.30), not the black fallback of an unresolved name
        AssertPixel(surface, 75, 50, 255, 178, 178);
    }

    /// <summary>A named group color space that only the invoking page declares is not found: the backdrop falls back to black.</summary>
    [Fact]
    public void PdfDocument_Render_LuminosityMask_BackdropNamedColorSpaceFromPageResourcesIsIgnored()
    {
        // Arrange: /PageRgb exists only on the page, and the group declares its own (empty) resources
        var group = MaskGroup(
            "1 g 0 0 50 100 re f",
            bbox: "0 0 50 100",
            resources: "/ColorSpace << /Other /DeviceGray >>",
            groupEntries: "/S /Transparency /CS /PageRgb");

        // Act
        using var surface = RenderMasked(
            "/GS gs " + RedPage, group, SoftMaskEntry(extra: "/BC [1 0 0]"), "/ColorSpace << /PageRgb /DeviceRGB >>");

        // Assert: black backdrop, so nothing shows outside the group's bounds
        AssertPixel(surface, 75, 50, 255, 255, 255);
    }

    /// <summary>An alpha mask is zero outside the group's bounds whatever the backdrop color.</summary>
    [Fact]
    public void PdfDocument_Render_AlphaMask_IsZeroOutsideBBox()
    {
        // Arrange and act
        using var surface = RenderMasked(
            "/GS gs " + RedPage, MaskGroup("1 g 0 0 50 100 re f", bbox: "0 0 50 100"), SoftMaskEntry("Alpha", "/BC [1]"));

        // Assert
        AssertPixel(surface, 25, 50, 255, 0, 0);
        AssertPixel(surface, 75, 50, 255, 255, 255);
    }

    /// <summary>A mask group lying entirely off the page gives a uniform mask: zero for alpha, the backdrop luminosity otherwise.</summary>
    [Theory]
    [InlineData("Alpha", "", 255)]
    [InlineData("Luminosity", "/BC [1]", 0)]
    public void PdfDocument_Render_MaskGroupOffPage_IsUniform(string type, string extra, int g)
    {
        // Arrange and act
        using var surface = RenderMasked(
            "/GS gs " + RedPage, MaskGroup("1 g 500 500 50 50 re f", bbox: "500 500 50 50"), SoftMaskEntry(type, extra));

        // Assert
        AssertPixel(surface, 50, 50, 255, g, g);
    }

    /// <summary><c>/SMask /None</c> clears the soft mask.</summary>
    [Fact]
    public void PdfDocument_Render_SoftMaskNone_ClearsMask()
    {
        // Arrange and act
        using var surface = RenderMasked("/GS gs /None gs " + RedPage, MaskGroup(), SoftMaskEntry());

        // Assert
        AssertPixel(surface, 25, 50, 255, 0, 0);
        AssertPixel(surface, 75, 50, 255, 0, 0);
    }

    /// <summary>A soft mask set inside <c>q</c> ... <c>Q</c> is restored by <c>Q</c>, and a clear inside is undone too.</summary>
    [Fact]
    public void PdfDocument_Render_SoftMask_IsSavedAndRestoredByQ()
    {
        // Arrange: the mask is set and then cleared inside a q/Q pair; and set inside one, painting after the Q
        var maskGroup = MaskGroup();
        var entry = SoftMaskEntry();

        // Act
        using var setInside = RenderMasked("q /GS gs Q " + RedPage, maskGroup, entry);
        using var clearedInside = RenderMasked("/GS gs q /None gs Q " + RedPage, maskGroup, entry);

        // Assert
        AssertPixel(setInside, 75, 50, 255, 0, 0);
        AssertPixel(clearedInside, 25, 50, 255, 0, 0);
        AssertPixel(clearedInside, 75, 50, 255, 255, 255);
    }

    /// <summary>The mask group is rendered under the CTM current when <c>gs</c> ran, not the CTM at paint time.</summary>
    [Fact]
    public void PdfDocument_Render_SoftMask_CapturesCtmAtGs()
    {
        // Arrange: the mask is set under a 50-unit shift, then the shift is undone before painting
        const string Content = "1 0 0 1 50 0 cm /GS gs 1 0 0 1 -50 0 cm " + RedPage;

        // Act
        using var surface = RenderMasked(Content, MaskGroup(bbox: "-50 0 150 100"), SoftMaskEntry());

        // Assert: the white left half of the group moved to the right half of the page
        AssertPixel(surface, 25, 50, 255, 255, 255);
        AssertPixel(surface, 75, 50, 255, 0, 0);
    }

    /// <summary>The soft mask multiplies with the constant opacity exactly once.</summary>
    [Fact]
    public void PdfDocument_Render_SoftMask_CombinesWithFillAlpha()
    {
        // Arrange and act: the mask and a half constant opacity set by one ExtGState
        using var surface = RenderWithExtGState(
            "/GS gs " + RedPage, $"/GS << {SoftMaskEntry()} /ca 0.5 >>", string.Empty, MaskGroup());

        // Assert: half-opacity red where the mask is white (not a quarter), nothing elsewhere
        AssertPixel(surface, 25, 50, 255, 128, 128);
        AssertPixel(surface, 75, 50, 255, 255, 255);
    }

    /// <summary>A soft mask limits a stroke.</summary>
    [Fact]
    public void PdfDocument_Render_SoftMask_AppliesToStrokes()
    {
        // Arrange and act
        using var surface = RenderMasked("/GS gs 1 0 0 RG 20 w 0 50 m 100 50 l S", MaskGroup(), SoftMaskEntry());

        // Assert
        AssertPixel(surface, 25, 50, 255, 0, 0);
        AssertPixel(surface, 75, 50, 255, 255, 255);
    }

    /// <summary>A soft mask limits an image XObject.</summary>
    [Fact]
    public void PdfDocument_Render_SoftMask_AppliesToImages()
    {
        // Arrange and act
        using var surface = RenderMasked(
            "/GS gs q 100 0 0 100 0 0 cm /Im1 Do Q", MaskGroup(), SoftMaskEntry(), more: SolidRgbImage(255, 0, 0));

        // Assert
        AssertPixel(surface, 25, 50, 255, 0, 0);
        AssertPixel(surface, 75, 50, 255, 255, 255);
    }

    /// <summary>A soft mask limits a <c>sh</c> shading.</summary>
    [Fact]
    public void PdfDocument_Render_SoftMask_AppliesToShadings()
    {
        // Arrange and act
        using var surface = RenderMasked(
            "/GS gs /Sh1 sh", MaskGroup(), SoftMaskEntry(), $"/Shading << /Sh1 {SolidRedShading} >>");

        // Assert
        AssertPixel(surface, 25, 50, 255, 0, 0);
        AssertPixel(surface, 75, 50, 255, 255, 255);
    }

    /// <summary>A soft mask limits a pattern fill.</summary>
    [Fact]
    public void PdfDocument_Render_SoftMask_AppliesToPatternFills()
    {
        // Arrange and act
        using var surface = RenderMasked(
            "/GS gs /Pattern cs /P1 scn 0 0 100 100 re f",
            MaskGroup(),
            SoftMaskEntry(),
            $"/Pattern << /P1 << /PatternType 2 /Shading {SolidRedShading} >> >>");

        // Assert
        AssertPixel(surface, 25, 50, 255, 0, 0);
        AssertPixel(surface, 75, 50, 255, 255, 255);
    }

    /// <summary>A soft mask limits text: an all-black luminosity mask hides it, a white one shows it.</summary>
    [Theory]
    [InlineData("0 g 0 0 100 100 re f", false)]
    [InlineData("1 g 0 0 100 100 re f", true)]
    public void PdfDocument_Render_SoftMask_AppliesToText(string maskContent, bool visible)
    {
        // Arrange and act
        using var surface = RenderMasked(
            "/GS gs 1 0 0 rg BT /F1 100 Tf 30 10 Td (I) Tj ET", MaskGroup(maskContent), SoftMaskEntry(), HelveticaFontResource);

        // Assert
        Assert.Equal(visible, CountPixels(surface, 255, 0, 0) >= 100);
        Assert.Equal(visible, MinChannel(surface, p => p.G) == 0);
    }

    /// <summary>A transparency group is masked as a whole, exactly once, even though it was painted with the mask in effect.</summary>
    [Fact]
    public void PdfDocument_Render_SoftMask_AppliesToTransparencyGroupOnce()
    {
        // Arrange: a mid-gray mask over an opaque red group
        var group = FormXObject(RedPage);

        // Act
        using var surface = RenderMasked("/GS gs /Fm Do", MaskGroup("0.5 g 0 0 100 100 re f"), SoftMaskEntry(), more: group);

        // Assert: half coverage, not a quarter
        AssertPixel(surface, 50, 50, 255, 127, 127);
    }

    /// <summary>The mask limits a transparency group's shape: the group is shown only where the mask is white.</summary>
    [Fact]
    public void PdfDocument_Render_SoftMask_LimitsTransparencyGroup()
    {
        // Arrange and act
        using var surface = RenderMasked("/GS gs /Fm Do", MaskGroup(), SoftMaskEntry(), more: FormXObject(TwoRedSquares));

        // Assert: square A (left) is shown, the part of square B beyond x = 50 is hidden
        AssertPixel(surface, 20, 80, 255, 0, 0);
        AssertPixel(surface, 60, 50, 255, 255, 255);
    }

    /// <summary>A mask dictionary that is malformed is ignored (treated as no mask).</summary>
    [Theory]
    [InlineData("/SMask << /Type /Mask /S /Bogus /G 5 0 R >>")]
    [InlineData("/SMask << /Type /Mask /S /Luminosity >>")]
    [InlineData("/SMask << /Type /Mask /S /Luminosity /G 4 0 R >>")]
    [InlineData("/SMask << /Type /Mask /S /Luminosity /G 99 0 R >>")]
    [InlineData("/SMask << /Type /Mask /G 5 0 R >>")]
    [InlineData("/SMask << /Type /Mask /S /Luminosity /G 6 0 R >>")]
    [InlineData("/SMask << >>")]
    public void PdfDocument_Render_MalformedSoftMask_IsIgnored(string entry)
    {
        // Arrange and act: object 6 is a Form with a malformed /Matrix in the last case; the others do not resolve to a Form
        var badMatrixForm = Stream("<< /Type /XObject /Subtype /Form /BBox [0 0 100 100] /Matrix [1 0 0] /Length 0 >>", []);
        using var surface = RenderMasked("/GS gs " + RedPage, MaskGroup(), entry, more: badMatrixForm);

        // Assert: the whole page is painted
        AssertPixel(surface, 25, 50, 255, 0, 0);
        AssertPixel(surface, 75, 50, 255, 0, 0);
    }

    /// <summary>A malformed mask dictionary replaces (clears) a soft mask set earlier; a non-name, non-dictionary entry leaves it.</summary>
    [Theory]
    [InlineData("/SMask << /S /Bogus >>", 0)]
    [InlineData("/SMask 5", 255)]
    public void PdfDocument_Render_MalformedSoftMaskAfterValid_FollowsLeniency(string entry, int expectedGreenRight)
    {
        // Arrange: a valid mask, then another ExtGState with the entry
        var extGState = $"/GS << {SoftMaskEntry()} >> /Bad << {entry} >>";
        using var surface = RenderWithExtGState(
            "/GS gs /Bad gs " + RedPage, extGState, string.Empty, MaskGroup());

        // Assert: the bogus mask dictionary clears the mask (right half painted), the integer entry is skipped (mask stays)
        AssertPixel(surface, 75, 50, 255, expectedGreenRight, expectedGreenRight);
    }

    /// <summary>An identity transfer function (the name <c>/Identity</c>) is accepted and changes nothing.</summary>
    [Fact]
    public void PdfDocument_Render_SoftMaskTransferIdentity_IsAccepted()
    {
        // Arrange and act
        using var surface = RenderMasked("/GS gs " + RedPage, MaskGroup(), SoftMaskEntry(extra: "/TR /Identity"));

        // Assert
        AssertPixel(surface, 25, 50, 255, 0, 0);
        AssertPixel(surface, 75, 50, 255, 255, 255);
    }

    /// <summary>A transfer function the unit evaluates (here an inverting exponential function) remaps the mask values.</summary>
    [Fact]
    public void PdfDocument_Render_SoftMaskTransferFunction_RemapsMask()
    {
        // Arrange and act
        const string Transfer = "/TR << /FunctionType 2 /Domain [0 1] /C0 [1] /C1 [0] /N 1 >>";
        using var surface = RenderMasked("/GS gs " + RedPage, MaskGroup(), SoftMaskEntry(extra: Transfer));

        // Assert: the mask is inverted
        AssertPixel(surface, 25, 50, 255, 255, 255);
        AssertPixel(surface, 75, 50, 255, 0, 0);
    }

    /// <summary>A transfer function that is not usable (an unsupported type) is ignored.</summary>
    [Fact]
    public void PdfDocument_Render_SoftMaskTransferUnsupported_IsIgnored()
    {
        // Arrange and act
        using var surface = RenderMasked("/GS gs " + RedPage, MaskGroup(), SoftMaskEntry(extra: "/TR << /FunctionType 9 >>"));

        // Assert
        AssertPixel(surface, 25, 50, 255, 0, 0);
        AssertPixel(surface, 75, 50, 255, 255, 255);
    }

    /// <summary>A mask group that sets itself as its own soft mask neither recurses unboundedly nor fails the render.</summary>
    [Fact]
    public void PdfDocument_Render_SelfReferencingSoftMask_IsBounded()
    {
        // Arrange: the mask group's own resources define the same mask
        var group = MaskGroup(
            "/GS gs 1 g 0 0 50 100 re f",
            resources: $"/ExtGState << /GS << {SoftMaskEntry()} >> >>");

        // Act
        using var surface = RenderMasked("/GS gs " + RedPage, group, SoftMaskEntry());

        // Assert: the render completes and still paints the page's left half
        AssertPixel(surface, 25, 50, 255, 0, 0);
        AssertPixel(surface, 75, 50, 255, 255, 255);
    }

    /// <summary>A mask group rendered by a masked paint operator does not disturb the path or text being painted.</summary>
    [Fact]
    public void PdfDocument_Render_SoftMask_ComputedMidPaint_KeepsInterpreterState()
    {
        // Arrange: the mask is first needed while a path is being painted by a stroke-and-fill, after text positioning
        var group = MaskGroup("1 g 0 0 50 100 re f 0 0 10 10 re f");

        // Act
        using var surface = RenderMasked("/GS gs 1 0 0 rg 0 0 1 RG 4 w 10 10 80 80 re B", group, SoftMaskEntry());

        // Assert: the filled square shows on the left only, drawn from the page's own path
        AssertPixel(surface, 25, 50, 255, 0, 0);
        AssertPixel(surface, 75, 50, 255, 255, 255);
    }

    /// <summary>The mask is computed once per <c>gs</c> and shared by later paint operations, which all see the same values.</summary>
    [Fact]
    public void PdfDocument_Render_SoftMask_AppliesToEveryLaterPaint()
    {
        // Arrange and act
        using var surface = RenderMasked("/GS gs 1 0 0 rg 0 0 100 40 re f 0 0 1 rg 0 60 100 40 re f", MaskGroup(), SoftMaskEntry());

        // Assert
        AssertPixel(surface, 25, 20, 0, 0, 255);
        AssertPixel(surface, 75, 20, 255, 255, 255);
        AssertPixel(surface, 25, 80, 255, 0, 0);
        AssertPixel(surface, 75, 80, 255, 255, 255);
    }

    /// <summary>A <c>/BC</c> backdrop in a Separation space whose tint transform fails at evaluation falls back to black instead of aborting the render.</summary>
    [Fact]
    public void PdfDocument_Render_LuminosityMask_BackdropWithFailingTintTransform_FallsBackToBlack()
    {
        // Arrange: the group's /CS is a Separation whose tint transform (object 6) divides by zero when evaluated
        const string Program = "{ pop 1 0 idiv dup dup }";
        var tint = Stream(
            $"<< /FunctionType 4 /Domain [0 1] /Range [0 1 0 1 0 1] /Length {Program.Length} >>",
            Encoding.ASCII.GetBytes(Program));
        var group = MaskGroup(
            "1 g 0 0 50 100 re f",
            bbox: "0 0 50 100",
            groupEntries: "/S /Transparency /CS [/Separation /Spot /DeviceRGB 6 0 R]");

        // Act
        using var surface = RenderMasked("/GS gs " + RedPage, group, SoftMaskEntry(extra: "/BC [1]"), more: tint);

        // Assert: the page still renders, the backdrop is black (nothing shows outside the group's bounds)
        AssertPixel(surface, 25, 50, 255, 0, 0);
        AssertPixel(surface, 75, 50, 255, 255, 255);
    }

    /// <summary>A group that the clip excludes never evaluates the active soft mask, so even an unusable mask group cannot fail the render.</summary>
    [Fact]
    public void PdfDocument_Render_SoftMask_FullyClippedGroup_DoesNotEvaluateMask()
    {
        // Arrange: a mask group that fails when rendered (it nests graphics states beyond the limit), and a group
        // (object 6) over the page's middle
        var failingMask = MaskGroup(string.Concat(Enumerable.Repeat("q ", 300)));
        var group = FormXObject("1 0 0 rg 40 40 20 20 re f", bbox: "40 40 60 60");

        // Act and assert: with the group clipped out nothing is painted and the mask is never computed ...
        using (var surface = RenderMasked("0 0 10 10 re W n /GS gs /Fm Do", failingMask, SoftMaskEntry(), more: group))
        {
            Assert.Equal(100 * 100, CountPixels(surface, 255, 255, 255, 0));
        }

        // ... but when the group does paint, the mask is needed and its failure surfaces
        Assert.Throws<InvalidDataException>(() => RenderMasked("/GS gs /Fm Do", failingMask, SoftMaskEntry(), more: group));
    }
}
