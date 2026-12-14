using System.Numerics;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Drawing;
using DemaConsulting.CanvasNet.Geometry;

namespace DemaConsulting.CanvasNet.Pdf;

public sealed partial class PdfDocument
{
    /// <summary>
    ///     The device-space (pixel) stroke line width substituted for a literal (or
    ///     effectively-zero, see <see cref="DeviceLineWidth"/>) <see cref="GraphicsState.LineWidth"/>,
    ///     implementing the PDF specification's "a line width of 0 shall be rendered as the
    ///     thinnest line that can be rendered at device resolution" rule (interpreted here as
    ///     exactly one device pixel, painted at full opacity). This floor is deliberately applied
    ///     <em>only</em> to the zero-width case - see <see cref="MinimumPositiveDeviceLineWidth"/>
    ///     for why a genuinely positive, sub-pixel user-space width must <em>not</em> reuse this
    ///     same one-pixel floor.
    /// </summary>
    private const float MinimumDeviceLineWidth = 1f;

    /// <summary>
    ///     The smallest device-space (pixel) stroke line width <see cref="DeviceLineWidth"/> ever
    ///     passes through for a genuinely positive <see cref="GraphicsState.LineWidth"/> - a purely
    ///     numerical-safety floor, not a visual-weight floor like <see cref="MinimumDeviceLineWidth"/>.
    /// </summary>
    /// <remarks>
    ///     A small-but-nonzero user-space width (e.g. <c>0.25 w</c>) legitimately resolves to a
    ///     sub-device-pixel stroke, which <see cref="Drawing.PathFiller"/>'s antialiased
    ///     scanline-coverage rasterizer renders correctly as a partially-transparent, genuinely
    ///     thinner line, preserving a thin stroke's true visual weight instead of forcing it up to a
    ///     full opaque device pixel. This constant exists only to keep <see cref="Drawing.StrokeStyle"/>'s
    ///     outline geometry from becoming zero-area or numerically degenerate as the device width
    ///     approaches zero (<see cref="Drawing.StrokeStyle"/>'s own constructor already rejects a
    ///     width <c>&lt;= 0</c> outright).
    /// </remarks>
    private const float MinimumPositiveDeviceLineWidth = 0.1f;

    /// <summary>
    ///     The largest user-space <see cref="GraphicsState.LineWidth"/> magnitude
    ///     <see cref="DeviceLineWidth"/> still treats as "effectively zero" (the PDF spec's
    ///     "thinnest renderable line" case) rather than as a genuinely positive width to scale and
    ///     preserve. A vanishingly small positive width (for example from an authoring tool's
    ///     floating-point rounding) is not meaningfully distinguishable from zero; the value is far
    ///     below any width a real PDF would intentionally author, so it never reclassifies a
    ///     genuinely intended thin stroke (for example <c>0.001 w</c>) as zero.
    /// </summary>
    private const float ZeroLineWidthTolerance = 1e-6f;

    /// <summary>The surface the render in progress paints onto (a scratch layer while a transparency group is rendered).</summary>
    private Surface _surface = null!;

    /// <summary>
    ///     The resolved <c>/Resources</c> dictionary of the content currently being interpreted (the page, a
    ///     Form, a tiling cell), against which <c>/ColorSpace</c>, <c>/Pattern</c>, <c>/Shading</c> and
    ///     <c>/ExtGState</c> names resolve; <see langword="null"/> when there is none.
    /// </summary>
    private PdfObject? _resources;

    /// <summary>
    ///     The page's own initial current transformation matrix (the base CTM the top-level render call was
    ///     invoked with), captured once per render and never mutated by any subsequent <c>cm</c>/Form matrix
    ///     composition - used by <c>PatternToDeviceTransform</c> to anchor a pattern's own <c>/Matrix</c>
    ///     against the page's default coordinate system, per PDF 32000-1 &#xA7;8.7.3.1, rather than
    ///     against whatever CTM happens to be active when the pattern is painted.
    /// </summary>
    private Matrix3x2 _pageInitialCtm;

    /// <summary>
    ///     Strokes <paramref name="path"/> with the current paint state's stroke style
    ///     (<see cref="GraphicsState.LineWidth"/>/<see cref="GraphicsState.LineCap"/>/
    ///     <see cref="GraphicsState.LineJoin"/>/<see cref="GraphicsState.MiterLimit"/>/dash
    ///     pattern, all scaled to device space), painting the resulting outline via a resolved
    ///     <c>/Pattern</c> stroke color space when one is set, or the plain
    ///     <see cref="GraphicsState.StrokeColor"/> otherwise.
    /// </summary>
    /// <param name="path">The already device-space path (or glyph outline) to stroke.</param>
    private void PaintStroke(Geometry.Path path)
    {
        // A stroke color that could not be resolved (see KitColor.Paintable) leaves nothing to paint with
        if (!_gs.StrokePaintable)
        {
            return;
        }
        var style = new StrokeStyle(
            DeviceLineWidth(),
            _gs.LineCap,
            _gs.LineJoin,
            Math.Max(_gs.MiterLimit, 1f),
            ScaledDashArray(),
            ScaledDashPhase());
        var outline = PathStroker.Stroke(path, style);
        if (_gs.StrokeColorSpace.Kind == PdfColorSpace.Family.Pattern && _gs.StrokePattern is not null)
        {
            var pattern = _gs.StrokePattern;
            PaintBlended(
                _gs.StrokeAlpha,
                solidColor: false,
                () => outline.GetBounds(),
                () => PaintPatternFill(outline, FillRule.NonZero, pattern, _gs.StrokeColor));
        }
        else
        {
            PaintBlended(
                _gs.StrokeAlpha,
                solidColor: true,
                () => outline.GetBounds(),
                () => PathFiller.Fill(_surface, outline, SolidStrokeColor(), _gs.Clip, FillRule.NonZero));
        }
    }

    /// <summary>
    ///     Fills <paramref name="path"/> with the current fill paint - the resolved <c>/Pattern</c>
    ///     when a Pattern fill color space is selected, otherwise <see cref="GraphicsState.FillColor"/> -
    ///     under the current constant fill opacity and blend mode (<see cref="PaintBlended"/>).
    /// </summary>
    /// <param name="path">The already device-space path to fill.</param>
    /// <param name="fillRule">The fill rule to apply.</param>
    private void PaintFill(Geometry.Path path, FillRule fillRule)
    {
        // A fill color that could not be resolved (see KitColor.Paintable) leaves nothing to paint with
        if (!_gs.FillPaintable)
        {
            return;
        }

        if (_gs.FillColorSpace.Kind == PdfColorSpace.Family.Pattern && _gs.FillPattern is not null)
        {
            var pattern = _gs.FillPattern;
            PaintBlended(
                _gs.FillAlpha,
                solidColor: false,
                () => path.GetBounds(),
                () => PaintPatternFill(path, fillRule, pattern, _gs.FillColor));
        }
        else
        {
            PaintSolidFill(path, fillRule);
        }
    }

    /// <summary>
    ///     Fills <paramref name="path"/> with the flat <see cref="GraphicsState.FillColor"/> under
    ///     the current constant fill opacity and blend mode (<see cref="PaintBlended"/>).
    /// </summary>
    /// <param name="path">The already device-space path to fill.</param>
    /// <param name="fillRule">The fill rule to apply.</param>
    private void PaintSolidFill(Geometry.Path path, FillRule fillRule) =>
        PaintBlended(
            _gs.FillAlpha,
            solidColor: true,
            () => path.GetBounds(),
            () => PathFiller.Fill(_surface, path, SolidFillColor(), _gs.Clip, fillRule));

    /// <summary>
    ///     Paints <paramref name="path"/> with a resolved <c>/Pattern</c>, shared identically by the fill and
    ///     stroke paths (<paramref name="path"/> is the stroke outline, not the original path geometry, when
    ///     called from the stroke branch).
    /// </summary>
    /// <param name="path">The already device-space path (or stroke outline) to paint.</param>
    /// <param name="fillRule">The fill rule to apply when rasterizing <paramref name="path"/>.</param>
    /// <param name="pattern">The resolved pattern to paint with.</param>
    /// <param name="currentColor">
    ///     The paint state's own fill/stroke color - for an uncolored (<c>/PaintType 2</c>) tiling pattern,
    ///     the tint color; unused for a colored (<c>/PaintType 1</c>) tiling pattern or a shading pattern.
    /// </param>
    /// <remarks>
    ///     A pattern that cannot be painted (a shading whose function or mesh cannot be evaluated, a tile too large,
    ///     a cell whose content cannot be read) is left out: the fill is skipped and noted, and the rest of the page
    ///     is still painted. A spent resource limit inside the cell is not skipped (see <see cref="IsReaderFailure"/>).
    /// </remarks>
    private void PaintPatternFill(Geometry.Path path, FillRule fillRule, ResolvedPattern pattern, Rgba32 currentColor)
    {
        try
        {
            PaintPatternFillCore(path, fillRule, pattern, currentColor);
        }
        catch (Exception ex) when (IsReaderFailure(ex))
        {
            RecordSkipped("pattern", "a pattern fill was not drawn", ex);
        }
    }

    /// <summary>The pattern painting of <see cref="PaintPatternFill"/>, which skips a pattern that fails.</summary>
    /// <param name="path">The already device-space path (or stroke outline) to paint.</param>
    /// <param name="fillRule">The fill rule to apply when rasterizing <paramref name="path"/>.</param>
    /// <param name="pattern">The resolved pattern to paint with.</param>
    /// <param name="currentColor">The paint state's own color (the tint of an uncolored tiling pattern).</param>
    private void PaintPatternFillCore(Geometry.Path path, FillRule fillRule, ResolvedPattern pattern, Rgba32 currentColor)
    {
        var patternToDevice = PatternToDeviceTransform(pattern);

        if (pattern.Kind == ResolvedPattern.PatternKind.Shading)
        {
            if (pattern.Mesh is { } mesh)
            {
                // Mesh shadings (types 4-7) honor /Background for pattern use (PDF 32000-1 §8.7.4.3).
                PaintMesh(mesh, patternToDevice, path, fillRule, applyBackground: true);
                return;
            }

            var gradient = BuildShadingGradient(pattern, patternToDevice, _surface.Width, _surface.Height);
            PathFiller.Fill(_surface, path, gradient, _gs.Clip, fillRule);
            return;
        }

        var tint = pattern.PaintType == 2 ? currentColor : (Rgba32?)null;
        var tilePaint = RenderTilingPatternCell(pattern, patternToDevice, tint);
        try
        {
            PathFiller.Fill(_surface, path, tilePaint, _gs.Clip, fillRule);
        }
        finally
        {
            tilePaint.Surface.Dispose();
        }
    }

    /// <summary>
    ///     Computes the current CTM's geometric-mean device-space scale factor, used to convert a
    ///     user-space stroke width/dash length into device pixel-space. A non-uniformly scaled or skewed CTM
    ///     makes "the" stroke width ill-defined in device space; this uses the well-established
    ///     <c>sqrt(|det(CTM.Linear)|)</c> approximation rather than an exactly anisotropic stroke.
    /// </summary>
    private float DeviceScale() => MatrixScale(_gs.CurrentTransform);

    /// <summary>
    ///     Computes <paramref name="m"/>'s own geometric-mean scale factor (<c>sqrt(|det(m)|)</c>), for an
    ///     arbitrary matrix (also used against a pattern-to-device transform).
    /// </summary>
    private static float MatrixScale(Matrix3x2 m)
    {
        var determinant = (m.M11 * m.M22) - (m.M12 * m.M21);
        return MathF.Sqrt(MathF.Abs(determinant));
    }

    /// <summary>
    ///     Computes the device-space (pixel) stroke width for the current paint state's user-space
    ///     <see cref="GraphicsState.LineWidth"/>, applying <see cref="DeviceScale"/> and one of two distinct
    ///     floors depending on whether the width is itself (effectively) zero: a zero width is the thinnest
    ///     renderable line (one full, opaque device pixel, <see cref="MinimumDeviceLineWidth"/>), while a
    ///     genuinely positive width passes through unchanged apart from the numerical-safety floor
    ///     <see cref="MinimumPositiveDeviceLineWidth"/>, so a sub-pixel stroke keeps its true,
    ///     antialiased visual weight.
    /// </summary>
    private float DeviceLineWidth()
    {
        if (_gs.LineWidth <= ZeroLineWidthTolerance)
        {
            return MinimumDeviceLineWidth;
        }

        return MathF.Max(_gs.LineWidth * DeviceScale(), MinimumPositiveDeviceLineWidth);
    }

    /// <summary>
    ///     Computes the device-space (pixel) dash array for the current paint state's user-space
    ///     <see cref="GraphicsState.DashArray"/>, applying <see cref="DeviceScale"/>.
    /// </summary>
    /// <returns>The scaled dash array, or <see langword="null"/> for a solid stroke.</returns>
    private float[]? ScaledDashArray()
    {
        if (_gs.DashArray is null)
        {
            return null;
        }

        var scale = DeviceScale();
        var scaled = new float[_gs.DashArray.Count];
        for (var i = 0; i < scaled.Length; i++)
        {
            scaled[i] = _gs.DashArray[i] * scale;
        }

        return scaled;
    }

    /// <summary>
    ///     Computes the device-space (pixel) dash phase for the current paint state's user-space
    ///     <see cref="GraphicsState.DashPhase"/>, applying <see cref="DeviceScale"/>.
    /// </summary>
    private float ScaledDashPhase() => _gs.DashPhase * DeviceScale();

    /// <summary>Reads an integer dictionary entry (resolving an indirect reference), or a default when absent.</summary>
    /// <exception cref="InvalidDataException">Thrown when the entry is present but not a number.</exception>
    private int GetIntEntry(PdfObject dictionary, string key, int defaultValue)
    {
        var entry = dictionary.Get(key);
        if (entry is null)
        {
            return defaultValue;
        }

        var resolved = Resolve(entry);
        if (resolved.Kind != PdfKind.Number)
        {
            throw new InvalidDataException($"/{key} must be a number.");
        }

        return (int)resolved.Number;
    }

    /// <summary>Reads a boolean dictionary entry (resolving an indirect reference), or a default when absent.</summary>
    /// <exception cref="InvalidDataException">Thrown when the entry is present but not a boolean.</exception>
    private bool GetBoolEntry(PdfObject dictionary, string key, bool defaultValue)
    {
        var entry = dictionary.Get(key);
        if (entry is null)
        {
            return defaultValue;
        }

        var resolved = Resolve(entry);
        if (resolved.Kind != PdfKind.Boolean)
        {
            throw new InvalidDataException($"/{key} must be a boolean.");
        }

        return resolved.Boolean;
    }
}
