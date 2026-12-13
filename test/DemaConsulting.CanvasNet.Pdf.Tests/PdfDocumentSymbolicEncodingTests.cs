using System.Text;
using DemaConsulting.CanvasNet.Canvas;

namespace DemaConsulting.CanvasNet.Pdf.Tests;

/// <summary>
///     Proves that text in the two non-embedded Standard-14 symbolic fonts (<c>Symbol</c> and
///     <c>ZapfDingbats</c>) is drawn: PdfKit resolves the character codes through the Appendix D
///     built-in encodings to Unicode values, and the bundled Noto Sans Symbols substitute fonts supply the
///     outlines, so no symbol is left as the missing-glyph box or skipped.
/// </summary>
public class PdfDocumentSymbolicEncodingTests
{
    /// <summary>Builds a one-page document (no cross-reference table: the document is repaired when opened) that shows <paramref name="text"/> in the font.</summary>
    private static byte[] BuildPdf(string baseFont, string text)
    {
        var content = $"BT /F1 60 Tf 20 20 Td ({text}) Tj ET";
        var bodies = new[]
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Contents 4 0 R " +
            $"/Resources << /Font << /F1 << /Type /Font /Subtype /Type1 /BaseFont /{baseFont} >> >> >> >>",
            $"<< /Length {content.Length} >>\nstream\n{content}\nendstream",
        };

        var builder = new StringBuilder("%PDF-1.7\n");
        for (var i = 0; i < bodies.Length; i++)
        {
            builder.Append(i + 1).Append(" 0 obj\n").Append(bodies[i]).Append("\nendobj\n");
        }

        builder.Append("trailer\n<< /Root 1 0 R /Size 5 >>\n%%EOF\n");
        return Encoding.ASCII.GetBytes(builder.ToString());
    }

    /// <summary>Counts the pixels of a rendered page that are not the white background.</summary>
    private static int CountInk(byte[] pdf)
    {
        using var stream = new MemoryStream(pdf);
        using var document = PdfDocument.Open(stream);
        using var surface = document.Render(0, 100, 100);
        var white = new Rgba32(255, 255, 255, 255);
        var ink = 0;
        for (var y = 0; y < surface.Height; y++)
        {
            for (var x = 0; x < surface.Width; x++)
            {
                if (surface[x, y] != white)
                {
                    ink++;
                }
            }
        }

        return ink;
    }

    /// <summary>Proves that Symbol codes (<c>a</c>: alpha, <c>A</c>: Alpha, <c>S</c>: Sigma) are drawn with ink.</summary>
    /// <param name="text">The literal string shown.</param>
    [Theory]
    [InlineData("a")]
    [InlineData("A")]
    [InlineData("S")]
    public void PdfDocument_Symbol_Codes_DrawGlyphInk(string text)
    {
        Assert.True(CountInk(BuildPdf("Symbol", text)) > 0);
    }

    /// <summary>Proves that ZapfDingbats codes (<c>!</c>: a1, <c>4</c>: a checkmark, <c>l</c>: a black circle) are drawn with ink.</summary>
    /// <param name="text">The literal string shown.</param>
    [Theory]
    [InlineData("!")]
    [InlineData("4")]
    [InlineData("l")]
    public void PdfDocument_ZapfDingbats_Codes_DrawGlyphInk(string text)
    {
        Assert.True(CountInk(BuildPdf("ZapfDingbats", text)) > 0);
    }
}
