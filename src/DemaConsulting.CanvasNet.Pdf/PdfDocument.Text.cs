using System.Numerics;
using DemaConsulting.CanvasNet.Drawing;
using DemaConsulting.CanvasNet.Geometry;

namespace DemaConsulting.CanvasNet.Pdf;

public sealed partial class PdfDocument
{
    /// <summary>
    ///     Fills and/or strokes the outline of a glyph, per the current text-rendering mode (a text clip is
    ///     applied by the adapter from one clip event; see <c>PdfDocument.PdfKit.Device.cs</c>).
    /// </summary>
    /// <param name="resolvedTtf">The font the glyph belongs to.</param>
    /// <param name="glyphIndex">The glyph index within <paramref name="resolvedTtf"/>.</param>
    /// <param name="trm">The text-rendering matrix (text space to device space) for the glyph.</param>
    private void PaintOutlineGlyph(DemaConsulting.CanvasNet.Fonts.TrueTypeFont resolvedTtf, int glyphIndex, Matrix3x2 trm)
    {
        var outline = resolvedTtf.GetGlyphOutline(glyphIndex);
        if (outline.Subpaths.Count == 0)
        {
            return;
        }

        var builder = new PathBuilder();
        builder.AppendPath(outline, Matrix3x2.CreateScale(1f / resolvedTtf.UnitsPerEm) * trm);
        var path = builder.Build();

        if (_gs.RenderMode is 0 or 2 or 4 or 6)
        {
            // Known pre-existing simplification: unlike the glyph-stroke step below (which does mirror a
            // Pattern stroke color space, via the shared PaintStroke helper), this glyph fill always uses
            // the flat fill color and does not mirror a Pattern fill color space the way the ordinary
            // path-painting operators do.
            PaintSolidFill(path, FillRule.NonZero);
        }

        if (_gs.RenderMode is 1 or 2 or 5 or 6)
        {
            PaintStroke(path);
        }
    }
}
