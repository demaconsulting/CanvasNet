using System.IO.Compression;
using System.Text;
using DemaConsulting.CanvasNet.Canvas;

namespace DemaConsulting.CanvasNet.Pdf.Tests;

/// <summary>
///     Tests of the ExtGState (<c>gs</c> operator) graphics-state parameters: constant fill/stroke
///     opacity (<c>/ca</c>, <c>/CA</c>), blend modes (<c>/BM</c>), and the cheap line parameters.
///     Expected colors are derived by hand from the ISO 32000-1 &#xA7;11.3.5 formulas; no other
///     viewer's output is used.
/// </summary>
public class PdfDocumentTransparencyTests
{
    private static readonly Rgba32 White = new(255, 255, 255, 255);

    // ---- helpers ----

    private static byte[] Stream(string dictionary, byte[] data)
    {
        var buffer = new List<byte>();
        buffer.AddRange(Encoding.ASCII.GetBytes(dictionary + "\nstream\n"));
        buffer.AddRange(data);
        buffer.AddRange("\nendstream"u8.ToArray());
        return [.. buffer];
    }

    private static byte[] BuildPdf(string content, string resources, params byte[][] extraBodies)
    {
        var contentBytes = Encoding.ASCII.GetBytes(content);
        var bodies = new List<byte[]>
        {
            "<< /Type /Catalog /Pages 2 0 R >>"u8.ToArray(),
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"u8.ToArray(),
            Encoding.ASCII.GetBytes(
                $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Contents 4 0 R /Resources << {resources} >> >>"),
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

    /// <summary>A fill with <c>/ca 0.5</c> mixes half of the paint into the backdrop.</summary>
    [Fact]
    public void PdfDocument_Render_FillAlpha_MixesPaintIntoBackdrop()
    {
        using var surface = RenderWithExtGState("/G1 gs 1 0 0 rg 10 10 80 80 re f", "/G1 << /ca 0.5 >>");

        AssertPixel(surface, 50, 50, 255, 128, 128);
        AssertPixel(surface, 5, 5, 255, 255, 255);
    }

    /// <summary>A stroke uses <c>/CA</c>, and <c>/ca</c> does not affect it.</summary>
    [Fact]
    public void PdfDocument_Render_StrokeAlpha_AppliesOnlyToStrokes()
    {
        using var surface = RenderWithExtGState(
            "/G1 gs 0 0 1 RG 20 w 0 50 m 100 50 l S", "/G1 << /CA 0.5 /ca 0 >>");

        AssertPixel(surface, 50, 50, 128, 128, 255);
    }

    /// <summary>The fill opacity does not affect a stroke, and <c>B</c> composites fill and stroke separately.</summary>
    [Fact]
    public void PdfDocument_Render_FillAndStroke_UseTheirOwnOpacities()
    {
        using var surface = RenderWithExtGState(
            "/G1 gs 1 0 0 rg 0 0 1 RG 10 w 20 20 60 60 re B", "/G1 << /ca 0.5 /CA 1 >>");

        AssertPixel(surface, 50, 50, 255, 128, 128);
        AssertPixel(surface, 20, 50, 0, 0, 255);
    }

    /// <summary>The opacity is part of the saved graphics state: <c>Q</c> restores it.</summary>
    [Fact]
    public void PdfDocument_Render_AlphaSetInsideQ_IsRestoredByQ()
    {
        using var surface = RenderWithExtGState(
            "q /G1 gs 1 0 0 rg 0 0 40 100 re f Q 0 0 1 rg 60 0 40 100 re f", "/G1 << /ca 0.5 >>");

        AssertPixel(surface, 20, 50, 255, 128, 128);
        AssertPixel(surface, 80, 50, 0, 0, 255, 0);
    }

    /// <summary>Opacity values are clamped to the range 0..1.</summary>
    [Theory]
    [InlineData("2", 255, 0, 0)]
    [InlineData("-1", 255, 255, 255)]
    public void PdfDocument_Render_AlphaOutOfRange_IsClamped(string value, int r, int g, int b)
    {
        using var surface = RenderWithExtGState("/G1 gs 1 0 0 rg 10 10 80 80 re f", $"/G1 << /ca {value} >>");

        AssertPixel(surface, 50, 50, r, g, b, 0);
    }

    /// <summary>An image XObject is drawn with the constant fill opacity.</summary>
    [Fact]
    public void PdfDocument_Render_FillAlpha_AppliesToImages()
    {
        using var surface = RenderWithExtGState(
            "/G1 gs q 80 0 0 80 10 10 cm /Im1 Do Q",
            "/G1 << /ca 0.5 >>",
            "/XObject << /Im1 5 0 R >>",
            SolidRgbImage(255, 0, 0));

        AssertPixel(surface, 50, 50, 255, 128, 128);
        AssertPixel(surface, 5, 5, 255, 255, 255);
    }

    /// <summary>A <c>sh</c> shading is painted with the constant fill opacity, inside the clip.</summary>
    [Fact]
    public void PdfDocument_Render_FillAlpha_AppliesToShadings()
    {
        const string Shading =
            "/Sh1 << /ShadingType 2 /ColorSpace /DeviceRGB /Coords [0 0 100 0] /Extend [true true] " +
            "/Function << /FunctionType 2 /Domain [0 1] /C0 [1 0 0] /C1 [1 0 0] /N 1 >> >>";
        using var surface = RenderWithExtGState(
            "10 10 80 80 re W n /G1 gs /Sh1 sh", "/G1 << /ca 0.5 >>", $"/Shading << {Shading} >>");

        AssertPixel(surface, 50, 50, 255, 128, 128);
        AssertPixel(surface, 5, 5, 255, 255, 255);
    }

    // ---- blend modes ----

    /// <summary>Yellow multiplied onto cyan is green.</summary>
    [Fact]
    public void PdfDocument_Render_BlendMultiply_YellowOverCyan_IsGreen()
    {
        using var surface = RenderWithExtGState(
            "0 1 1 rg 0 0 100 100 re f /M gs 1 1 0 rg 10 10 80 80 re f", "/M << /BM /Multiply >>");

        AssertPixel(surface, 50, 50, 0, 255, 0);
        AssertPixel(surface, 5, 5, 0, 255, 255);
    }

    /// <summary>
    ///     Every blend mode matches its ISO 32000-1 formula. The backdrop is (0.8, 0.2, 0.5) and the
    ///     source (0.4, 0.6, 0.5).
    /// </summary>
    [Theory]
    [InlineData("Normal", 102, 153, 128)]
    [InlineData("Compatible", 102, 153, 128)]
    [InlineData("Multiply", 82, 31, 64)]
    [InlineData("Screen", 224, 173, 191)]
    [InlineData("Overlay", 194, 61, 128)]
    [InlineData("Darken", 102, 51, 128)]
    [InlineData("Lighten", 204, 153, 128)]
    [InlineData("Difference", 102, 102, 0)]
    [InlineData("Exclusion", 143, 143, 128)]
    public void PdfDocument_Render_SeparableBlendMode_MatchesFormula(string mode, int r, int g, int b)
    {
        using var surface = RenderWithExtGState(
            "0.8 0.2 0.5 rg 0 0 100 100 re f /M gs 0.4 0.6 0.5 rg 10 10 80 80 re f", $"/M << /BM /{mode} >>");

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
        using var surface = RenderWithExtGState(
            $"{backdrop} 0 0 100 100 re f /M gs {source} 10 10 80 80 re f", $"/M << /BM /{mode} >>");

        AssertPixel(surface, 50, 50, 255, 73, 73, 3);
    }

    /// <summary><c>Hue</c> and <c>Saturation</c> keep the backdrop's luminosity.</summary>
    [Theory]
    [InlineData("Hue")]
    [InlineData("Saturation")]
    public void PdfDocument_Render_HueAndSaturationModes_KeepBackdropLuminosity(string mode)
    {
        using var surface = RenderWithExtGState(
            "0.2 0.5 0.8 rg 0 0 100 100 re f /M gs 0.9 0.3 0.1 rg 10 10 80 80 re f", $"/M << /BM /{mode} >>");

        var pixel = surface[50, 50];
        var luminosity = (0.3 * pixel.R) + (0.59 * pixel.G) + (0.11 * pixel.B);
        var backdropLuminosity = ((0.3 * 0.2) + (0.59 * 0.5) + (0.11 * 0.8)) * 255;
        Assert.InRange(luminosity, backdropLuminosity - 3, backdropLuminosity + 3);
    }

    /// <summary>A blend mode and an opacity combine: Multiply at 0.5 is halfway between backdrop and product.</summary>
    [Fact]
    public void PdfDocument_Render_BlendWithAlpha_MixesBlendResultIntoBackdrop()
    {
        using var surface = RenderWithExtGState(
            "0 1 1 rg 0 0 100 100 re f /M gs 1 1 0 rg 10 10 80 80 re f", "/M << /BM /Multiply /ca 0.5 >>");

        // Backdrop cyan (0,255,255), blended green (0,255,0): half of each.
        AssertPixel(surface, 50, 50, 0, 255, 128);
    }

    /// <summary>The first recognized name of a <c>/BM</c> array is used.</summary>
    [Fact]
    public void PdfDocument_Render_BlendModeArray_UsesFirstRecognizedName()
    {
        using var surface = RenderWithExtGState(
            "0 1 1 rg 0 0 100 100 re f /M gs 1 1 0 rg 10 10 80 80 re f", "/M << /BM [/Bogus /Multiply /Screen] >>");

        AssertPixel(surface, 50, 50, 0, 255, 0);
    }

    /// <summary>An unknown blend-mode name (alone, or an array of unknown names) selects Normal, replacing an earlier mode.</summary>
    [Theory]
    [InlineData("/BM /Bogus")]
    [InlineData("/BM [/Bogus /Unknown]")]
    public void PdfDocument_Render_UnknownBlendMode_SelectsNormal(string entry)
    {
        using var surface = RenderWithExtGState(
            "0 1 1 rg 0 0 100 100 re f /M gs /N gs 1 1 0 rg 10 10 80 80 re f",
            $"/M << /BM /Multiply >> /N << {entry} >>");

        AssertPixel(surface, 50, 50, 255, 255, 0, 0);
    }

    /// <summary>A blend mode is clipped by the current clipping path and confined to the painted object.</summary>
    [Fact]
    public void PdfDocument_Render_BlendMode_RespectsClip()
    {
        using var surface = RenderWithExtGState(
            "0 1 1 rg 0 0 100 100 re f 40 40 20 20 re W n /M gs 1 1 0 rg 0 0 100 100 re f", "/M << /BM /Multiply >>");

        AssertPixel(surface, 50, 50, 0, 255, 0);
        AssertPixel(surface, 30, 50, 0, 255, 255);
        AssertPixel(surface, 80, 50, 0, 255, 255);
    }

    /// <summary>Successive blended objects reuse scratch layers without leaving residue in each other's way.</summary>
    [Fact]
    public void PdfDocument_Render_SuccessiveBlendedFills_AreIndependent()
    {
        using var surface = RenderWithExtGState(
            "0 1 1 rg 0 0 100 100 re f /M gs 1 1 0 rg 10 10 20 20 re f 1 0 1 rg 60 60 20 20 re f 1 1 0 rg 15 15 10 10 re f",
            "/M << /BM /Multiply >>");

        AssertPixel(surface, 20, 80, 0, 255, 0);
        AssertPixel(surface, 70, 30, 0, 0, 255);
        AssertPixel(surface, 70, 80, 0, 255, 255);
        AssertPixel(surface, 50, 50, 0, 255, 255);
    }

    /// <summary>Blending applies to strokes too, with the stroke opacity.</summary>
    [Fact]
    public void PdfDocument_Render_BlendMode_AppliesToStrokes()
    {
        using var surface = RenderWithExtGState(
            "0 1 1 rg 0 0 100 100 re f /M gs 1 1 0 RG 20 w 0 50 m 100 50 l S", "/M << /BM /Multiply >>");

        AssertPixel(surface, 50, 50, 0, 255, 0);
    }

    // ---- leniency ----

    /// <summary>Entries of the wrong type, and a missing resource name, are ignored without error.</summary>
    [Theory]
    [InlineData("/G1 << /ca (text) /CA /X /BM 5 /LW -3 /LC 9 /LJ (x) /ML /Y /D 7 >>", "/G1 gs")]
    [InlineData("/G1 << /ca 0.5 >>", "/Missing gs")]
    [InlineData("/G1 << /ca 0.5 >>", "5 gs")]
    [InlineData("/G1 << /ca 0.5 >>", "gs")]
    [InlineData("/G1 << /ca 0.5 >>", "/G1 /G1 gs")]
    [InlineData("/G1 7", "/G1 gs")]
    public void PdfDocument_Render_MalformedExtGState_IsIgnored(string extGState, string operation)
    {
        using var surface = RenderWithExtGState($"{operation} 1 0 0 rg 10 10 80 80 re f", extGState);

        AssertPixel(surface, 50, 50, 255, 0, 0, 0);
    }

    /// <summary>A page without any <c>/ExtGState</c> resource ignores <c>gs</c>.</summary>
    [Fact]
    public void PdfDocument_Render_NoExtGStateResource_IgnoresGs()
    {
        using var surface = Render(BuildPdf("/G1 gs 1 0 0 rg 10 10 80 80 re f", string.Empty));

        AssertPixel(surface, 50, 50, 255, 0, 0, 0);
    }

    /// <summary>A bad entry does not stop the valid entries of the same dictionary from applying.</summary>
    [Fact]
    public void PdfDocument_Render_MixedValidAndInvalidEntries_AppliesValidOnes()
    {
        using var surface = RenderWithExtGState(
            "/G1 gs 1 0 0 rg 10 10 80 80 re f", "/G1 << /CA (bad) /ca 0.5 >>");

        AssertPixel(surface, 50, 50, 255, 128, 128);
    }

    // ---- line parameters ----

    /// <summary>The <c>/LW</c> entry sets the line width.</summary>
    [Fact]
    public void PdfDocument_Render_LineWidthEntry_SetsStrokeWidth()
    {
        using var surface = RenderWithExtGState("/G1 gs 0 50 m 100 50 l S", "/G1 << /LW 20 >>");

        AssertPixel(surface, 50, 58, 0, 0, 0, 0);
        AssertPixel(surface, 50, 70, 255, 255, 255, 0);
    }

    /// <summary>The <c>/D</c> entry sets the dash pattern, and <c>/LC</c> the cap.</summary>
    [Fact]
    public void PdfDocument_Render_DashEntry_SetsDashPattern()
    {
        using var surface = RenderWithExtGState(
            "/G1 gs 0 50 m 100 50 l S", "/G1 << /LW 10 /D [[20 20] 0] /LC 0 >>");

        AssertPixel(surface, 10, 50, 0, 0, 0, 0);
        AssertPixel(surface, 30, 50, 255, 255, 255, 0);
    }

    /// <summary>The <c>/LC</c>, <c>/LJ</c> and <c>/ML</c> entries are accepted and a valid cap extends a zero-length dash.</summary>
    [Fact]
    public void PdfDocument_Render_CapJoinAndMiterEntries_Apply()
    {
        using var surface = RenderWithExtGState(
            "/G1 gs 30 50 m 70 50 l S", "/G1 << /LW 20 /LC 2 /LJ 1 /ML 2 >>");

        // A square cap extends the line 10 beyond its end point.
        AssertPixel(surface, 77, 50, 0, 0, 0, 0);
    }
}
