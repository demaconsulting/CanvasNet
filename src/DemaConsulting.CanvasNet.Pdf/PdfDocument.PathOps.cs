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
    ///     thinner line - exactly how PDFium and other mature PDF renderers preserve a thin
    ///     stroke's true visual weight instead of forcing it up to a full opaque device pixel.
    ///     Reusing <see cref="MinimumDeviceLineWidth"/> here (the pre-fix behavior) made every
    ///     width below one device pixel - whether <c>0.9</c> or <c>0.01</c> - paint identically to
    ///     a full <c>1 w</c> stroke, which is the reported "hairline strokes drawn heavier than
    ///     PDFium" defect. This constant exists only to keep <see cref="Drawing.StrokeStyle"/>'s
    ///     outline geometry from becoming zero-area or numerically degenerate as the device width
    ///     approaches zero (<see cref="Drawing.StrokeStyle"/>'s own constructor already rejects a
    ///     width <c>&lt;= 0</c> outright); <see cref="Drawing.PathStroker.Stroke"/> and
    ///     <see cref="Drawing.PathFiller.Fill(Canvas.Surface, Geometry.Path, Canvas.Rgba32, ClipMask?, FillRule, float)"/>
    ///     were inspected and confirmed to require only a strictly-positive width to produce
    ///     correct, non-crashing, non-degenerate outline/coverage geometry - neither imposes its
    ///     own minimum-width assumption, so <c>0.1f</c> (an order of magnitude below the smallest
    ///     width this renderer is expected to receive from real content) is used purely to avoid
    ///     floating-point-scale edge cases, not to preserve visual weight.
    /// </remarks>
    private const float MinimumPositiveDeviceLineWidth = 0.1f;

    /// <summary>
    ///     The largest user-space <see cref="GraphicsState.LineWidth"/> magnitude
    ///     <see cref="DeviceLineWidth"/> still treats as "effectively zero" (the PDF spec's
    ///     "thinnest renderable line" case) rather than as a genuinely positive width to scale and
    ///     preserve.
    /// </summary>
    /// <remarks>
    ///     A strict <c>&lt;= 0f</c> comparison would be sufficient for a literal <c>0 w</c>, but a
    ///     content stream can also set a vanishingly small positive width (e.g. from an upstream
    ///     authoring tool's floating-point rounding) that is not meaningfully distinguishable from
    ///     zero; this tiny epsilon treats both identically as "thinnest renderable line" rather
    ///     than letting such noise fall through to <see cref="MinimumPositiveDeviceLineWidth"/>'s
    ///     branch and paint as a barely-visible sliver. The value is far below any width a real
    ///     PDF would intentionally author (PDF coordinates are typically whole points or simple
    ///     fractions), so it never reclassifies a genuinely intended thin stroke (e.g. <c>0.001 w</c>)
    ///     as zero - see <c>PdfDocument_PathOps_Stroke_SubEpsilonWidth_RendersVisibleLine</c>.
    /// </remarks>
    private const float ZeroLineWidthTolerance = 1e-6f;

    /// <summary>
    ///     The path currently under construction by the path-construction operators, for the
    ///     content stream currently being executed by <see cref="ExecuteContentStream"/>.
    ///     Cleared after every path-painting operator; the surrounding graphics state is
    ///     unaffected by that clear.
    /// </summary>
    private PathBuilder _pathBuilder = null!;

    /// <summary>
    ///     The current point, in <em>untransformed PDF user-space</em> coordinates (the CTM is
    ///     applied only when a point is actually baked into <see cref="_pathBuilder"/>) - tracked
    ///     separately from whatever point was last baked into the path builder because the
    ///     <c>v</c>/<c>y</c> curve-shorthand operators and <c>h</c>'s closepath both need the
    ///     current point in the same untransformed space the next operator's own operands arrive
    ///     in.
    /// </summary>
    private Vector2 _currentPoint;

    /// <summary>
    ///     The point, in untransformed PDF user-space coordinates, the current subpath most
    ///     recently started at (via <c>m</c> or <c>re</c>) - restored into
    ///     <see cref="_currentPoint"/> by <c>h</c>'s closepath.
    /// </summary>
    private Vector2 _subpathStart;

    /// <summary>
    ///     <see langword="true"/> once a subpath has been started (via <c>m</c>) and not yet
    ///     closed (via <c>h</c>, or implicitly by <c>re</c>'s own trailing closepath); mirrors
    ///     <see cref="Geometry.PathBuilder"/>'s own internal "can draw" state so a malformed
    ///     "draw before move" content stream is rejected with <see cref="InvalidDataException"/>
    ///     (this class's own convention for malformed content-derived input) rather than letting
    ///     <see cref="Geometry.PathBuilder"/>'s <see cref="InvalidOperationException"/> escape
    ///     unwrapped.
    /// </summary>
    private bool _hasOpenSubpath;

    /// <summary>
    ///     The fill rule a pending <c>W</c>/<c>W*</c> marked the current path under construction
    ///     to become the new clipping path under, or <see langword="null"/> when no <c>W</c>/
    ///     <c>W*</c> has been issued since the last path-painting operator cleared it.
    /// </summary>
    /// <remarks>
    ///     Per PDF 32000-1:2008 &#xA7;8.5.4, <c>W</c>/<c>W*</c> do not themselves alter the
    ///     clipping path - they merely "modify the current clipping path ... the new clipping
    ///     path shall be installed ... after the next painting operator has painted the path".
    ///     This field is therefore scoped identically to <see cref="_pathBuilder"/> (tracking the
    ///     path currently under construction, not the surrounding graphics state) rather than
    ///     living on <see cref="GraphicsState"/> itself - it is reset to <see langword="null"/>
    ///     by every path-painting operator in <see cref="PaintCurrentPath"/>, exactly like
    ///     <see cref="_pathBuilder"/> is cleared, regardless of whether a <c>W</c>/<c>W*</c> was
    ///     actually pending. <see cref="GraphicsState.Clip"/> - the clipping path actually in
    ///     effect, saved/restored by <c>q</c>/<c>Q</c> - is only ever written by
    ///     <see cref="PaintCurrentPath"/> once this field is non-<see langword="null"/>, never
    ///     directly by <see cref="OpMarkPendingClip"/>.
    /// </remarks>
    private FillRule? _pendingClipFillRule;

    /// <summary>Transforms a PDF user-space point into device pixel-space, via the current CTM.</summary>
    private Vector2 Transform(Vector2 userSpacePoint) => Vector2.Transform(userSpacePoint, _gs.CurrentTransform);

    private Vector2 Transform(double x, double y) => Transform(new Vector2((float)x, (float)y));

    /// <summary>Handles the <c>m x y</c> operator: starts a new subpath at <c>(x, y)</c>.</summary>
    /// <exception cref="InvalidDataException">
    ///     Thrown when <paramref name="operands"/> does not contain exactly 2 numbers.
    /// </exception>
    private void OpMoveTo(IReadOnlyList<PdfObject> operands)
    {
        var values = RequireNumbers(operands, "m", 2);
        var point = new Vector2((float)values[0], (float)values[1]);
        _pathBuilder.MoveTo(Transform(point));
        _currentPoint = point;
        _subpathStart = point;
        _hasOpenSubpath = true;
    }

    /// <summary>Handles the <c>l x y</c> operator: draws a line to <c>(x, y)</c>.</summary>
    /// <exception cref="InvalidDataException">
    ///     Thrown when <paramref name="operands"/> does not contain exactly 2 numbers, or when no
    ///     subpath is currently open.
    /// </exception>
    private void OpLineTo(IReadOnlyList<PdfObject> operands)
    {
        var values = RequireNumbers(operands, "l", 2);
        RequireOpenSubpath("l");
        var point = new Vector2((float)values[0], (float)values[1]);
        _pathBuilder.LineTo(Transform(point));
        _currentPoint = point;
    }

    /// <summary>
    ///     Handles the <c>c x1 y1 x2 y2 x3 y3</c> operator: draws a cubic Bezier curve to
    ///     <c>(x3, y3)</c> with the given control points.
    /// </summary>
    /// <exception cref="InvalidDataException">
    ///     Thrown when <paramref name="operands"/> does not contain exactly 6 numbers, or when no
    ///     subpath is currently open.
    /// </exception>
    private void OpCurveTo(IReadOnlyList<PdfObject> operands)
    {
        var values = RequireNumbers(operands, "c", 6);
        RequireOpenSubpath("c");
        var control1 = new Vector2((float)values[0], (float)values[1]);
        var control2 = new Vector2((float)values[2], (float)values[3]);
        var end = new Vector2((float)values[4], (float)values[5]);
        _pathBuilder.CubicBezierTo(Transform(control1), Transform(control2), Transform(end));
        _currentPoint = end;
    }

    /// <summary>
    ///     Handles the <c>v x2 y2 x3 y3</c> operator: draws a cubic Bezier curve to
    ///     <c>(x3, y3)</c> whose first control point is the current point.
    /// </summary>
    /// <exception cref="InvalidDataException">
    ///     Thrown when <paramref name="operands"/> does not contain exactly 4 numbers, or when no
    ///     subpath is currently open.
    /// </exception>
    private void OpCurveToV(IReadOnlyList<PdfObject> operands)
    {
        var values = RequireNumbers(operands, "v", 4);
        RequireOpenSubpath("v");
        var control2 = new Vector2((float)values[0], (float)values[1]);
        var end = new Vector2((float)values[2], (float)values[3]);
        _pathBuilder.CubicBezierTo(Transform(_currentPoint), Transform(control2), Transform(end));
        _currentPoint = end;
    }

    /// <summary>
    ///     Handles the <c>y x1 y1 x3 y3</c> operator: draws a cubic Bezier curve to
    ///     <c>(x3, y3)</c> whose second control point is the endpoint itself.
    /// </summary>
    /// <exception cref="InvalidDataException">
    ///     Thrown when <paramref name="operands"/> does not contain exactly 4 numbers, or when no
    ///     subpath is currently open.
    /// </exception>
    private void OpCurveToY(IReadOnlyList<PdfObject> operands)
    {
        var values = RequireNumbers(operands, "y", 4);
        RequireOpenSubpath("y");
        var control1 = new Vector2((float)values[0], (float)values[1]);
        var end = new Vector2((float)values[2], (float)values[3]);
        _pathBuilder.CubicBezierTo(Transform(control1), Transform(end), Transform(end));
        _currentPoint = end;
    }

    /// <summary>Handles the <c>h</c> operator: closes the current subpath.</summary>
    /// <remarks>
    ///     Per PDF 32000-1:2008 &#xA7;8.5.2.1, "If the current subpath is already closed, h shall
    ///     do nothing" - unlike <c>l</c>/<c>c</c>/<c>v</c>/<c>y</c> (which really do require an
    ///     open subpath to draw from), <c>h</c> issued with no open subpath (for example
    ///     immediately after a preceding <c>re</c>, which already self-closes - real-world
    ///     producers such as MuPDF/fitz routinely emit this redundant <c>re h</c> pairing) is
    ///     therefore a deliberate no-op, not a malformed-content error.
    /// </remarks>
    /// <exception cref="InvalidDataException">
    ///     Thrown when <paramref name="operands"/> is not empty.
    /// </exception>
    private void OpClosePath(IReadOnlyList<PdfObject> operands)
    {
        RequireOperandCount(operands, "h", 0);
        if (!_hasOpenSubpath)
        {
            return;
        }

        _pathBuilder.Close();
        _currentPoint = _subpathStart;
        _hasOpenSubpath = false;
    }

    /// <summary>
    ///     Handles the <c>re x y w h</c> operator: appends a closed rectangular subpath, built
    ///     directly from four transformed corner points plus a closepath, equivalent to
    ///     <c>m</c>/<c>l</c>/<c>l</c>/<c>l</c>/<c>h</c> but without re-dispatching through those
    ///     handlers' own operand-stack expectations.
    /// </summary>
    /// <exception cref="InvalidDataException">
    ///     Thrown when <paramref name="operands"/> does not contain exactly 4 numbers.
    /// </exception>
    private void OpRectangle(IReadOnlyList<PdfObject> operands)
    {
        var values = RequireNumbers(operands, "re", 4);
        var x = values[0];
        var y = values[1];
        var w = values[2];
        var h = values[3];

        _pathBuilder.MoveTo(Transform(x, y));
        _pathBuilder.LineTo(Transform(x + w, y));
        _pathBuilder.LineTo(Transform(x + w, y + h));
        _pathBuilder.LineTo(Transform(x, y + h));
        _pathBuilder.Close();

        // Per spec, 're' always starts a fresh, independently-closed subpath: the current point
        // ends at (x, y), and the subpath is already closed (no further draw op may follow
        // without an intervening 'm'/'re').
        _currentPoint = new Vector2((float)x, (float)y);
        _subpathStart = _currentPoint;
        _hasOpenSubpath = false;
    }

    /// <summary>
    ///     Handles the <c>W</c>/<c>W*</c> operators: marks that the current path under
    ///     construction shall become the new clipping path (interpreted under
    ///     <paramref name="fillRule"/> for clipping purposes - <see cref="FillRule.NonZero"/> for
    ///     <c>W</c>, <see cref="FillRule.EvenOdd"/> for <c>W*</c>) the next time a path-painting
    ///     operator executes, per PDF 32000-1:2008 &#xA7;8.5.4.
    /// </summary>
    /// <param name="fillRule">
    ///     The rule the pending clip path is interpreted under once applied by
    ///     <see cref="PaintCurrentPath"/> - see <see cref="_pendingClipFillRule"/>'s remarks for
    ///     why this is not applied immediately.
    /// </param>
    private void OpMarkPendingClip(FillRule fillRule) => _pendingClipFillRule = fillRule;

    /// <summary>
    ///     Paints (and always clears) the current path per one of the ten path-painting
    ///     operators' documented fill-rule/stroke/close-first combination, then - if a preceding
    ///     <c>W</c>/<c>W*</c> is pending (see <see cref="_pendingClipFillRule"/>) - installs the
    ///     just-painted path as the new clipping path, intersected with whatever clipping path
    ///     was already in effect.
    /// </summary>
    /// <param name="fill"><see langword="true"/> if the path is filled.</param>
    /// <param name="fillRule">The fill rule to apply, when <paramref name="fill"/> is <see langword="true"/>.</param>
    /// <param name="stroke"><see langword="true"/> if the path is stroked.</param>
    /// <param name="closeFirst">
    ///     <see langword="true"/> to close the current (already device-space-baked) subpath
    ///     before painting (the <c>s</c>/<c>b</c>/<c>b*</c> operators' documented behavior).
    /// </param>
    /// <remarks>
    ///     <para>
    ///     Every fill/stroke call this method makes is restricted to <see cref="GraphicsState.Clip"/>
    ///     as it stood <em>before</em> this method runs - a pending <c>W</c>/<c>W*</c>'s own new
    ///     clip only takes effect for painting operators issued <em>after</em> this one, exactly
    ///     per PDF 32000-1:2008 &#xA7;8.5.4's documented "the new clipping path shall be installed
    ///     ... after the next painting operator has painted the path" ordering - this is why the
    ///     pending-clip-apply step below runs last, after both the fill and stroke steps, rather
    ///     than before them.
    ///     </para>
    ///     <para>
    ///     The new clip is always the <em>intersection</em> of the previous
    ///     <see cref="GraphicsState.Clip"/> (if any) with the newly built one
    ///     (<see cref="ClipMask.Intersect"/>), never a wholesale replacement, matching the PDF
    ///     specification's own documented "the intersection of the current clipping path and the
    ///     newly constructed path" wording.
    ///     </para>
    /// </remarks>
    private void PaintCurrentPath(bool fill, FillRule fillRule, bool stroke, bool closeFirst)
    {
        if (closeFirst && _hasOpenSubpath)
        {
            _pathBuilder.Close();
            _currentPoint = _subpathStart;
            _hasOpenSubpath = false;
        }

        var path = _pathBuilder.Build();

        if (fill)
        {
            PaintFill(path, fillRule);
        }

        if (stroke)
        {
            PaintStroke(path);
        }

        if (_pendingClipFillRule is { } clipFillRule)
        {
            var newClip = ClipMask.FromPathOrNull(path, clipFillRule, _surface.Width, _surface.Height);
            _gs.Clip = ClipMask.Combine(_gs.Clip, newClip);
            _pendingClipFillRule = null;
        }

        // Per spec, every path-painting operator (including 'n') always clears the current
        // path. The surrounding graphics state is entirely unaffected by this clear.
        _pathBuilder.Clear();
        _hasOpenSubpath = false;
    }

    /// <summary>
    ///     Strokes <paramref name="path"/> with the current graphics state's stroke style
    ///     (<see cref="GraphicsState.LineWidth"/>/<see cref="GraphicsState.LineCap"/>/
    ///     <see cref="GraphicsState.LineJoin"/>/<see cref="GraphicsState.MiterLimit"/>/dash
    ///     pattern, all scaled to device space), painting the resulting outline via a resolved
    ///     <c>/Pattern</c> stroke color space when one is set, or the plain
    ///     <see cref="GraphicsState.StrokeColor"/> otherwise.
    /// </summary>
    /// <remarks>
    ///     Shared by <see cref="PaintCurrentPath"/> (for the path-painting operators'
    ///     <c>S</c>/<c>s</c>/<c>B</c>/<c>b</c>/<c>B*</c>/<c>b*</c> stroke step) and by
    ///     <see cref="ShowGlyph"/> (for <c>Tr</c> text-rendering modes 1/2, which stroke a
    ///     glyph's own device-space outline using this identical stroke style/paint logic).
    /// </remarks>
    /// <param name="path">The already device-space-baked path (or glyph outline) to stroke.</param>
    private void PaintStroke(Geometry.Path path)
    {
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
    /// <param name="path">The already device-space-baked path to fill.</param>
    /// <param name="fillRule">The fill rule to apply.</param>
    private void PaintFill(Geometry.Path path, FillRule fillRule)
    {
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
    /// <param name="path">The already device-space-baked path to fill.</param>
    /// <param name="fillRule">The fill rule to apply.</param>
    private void PaintSolidFill(Geometry.Path path, FillRule fillRule) =>
        PaintBlended(
            _gs.FillAlpha,
            solidColor: true,
            () => path.GetBounds(),
            () => PathFiller.Fill(_surface, path, SolidFillColor(), _gs.Clip, fillRule));

    /// <summary>
    ///     Paints <paramref name="path"/> with a resolved <c>/Pattern</c> (the Pattern-color-space
    ///     branch of <see cref="PaintCurrentPath"/>, shared identically by both the fill and
    ///     stroke paint paths - <paramref name="path"/> is the stroke outline, not the original
    ///     path geometry, when called from the stroke branch).
    /// </summary>
    /// <param name="path">The already device-space-baked path (or stroke outline) to paint.</param>
    /// <param name="fillRule">The fill rule to apply when rasterizing <paramref name="path"/>.</param>
    /// <param name="pattern">The resolved pattern to paint with.</param>
    /// <param name="currentColor">
    ///     The current graphics state's own <see cref="GraphicsState.FillColor"/>/
    ///     <see cref="GraphicsState.StrokeColor"/> - for an uncolored (<c>/PaintType 2</c>)
    ///     tiling pattern, this is the tint color set by <see cref="SetFillPattern"/>/
    ///     <see cref="SetStrokePattern"/> from the <c>scn</c>/<c>SCN</c> operand's own leading
    ///     numeric components; unused for a colored (<c>/PaintType 1</c>) tiling pattern or a
    ///     shading pattern.
    /// </param>
    private void PaintPatternFill(Geometry.Path path, FillRule fillRule, ResolvedPattern pattern, Rgba32 currentColor)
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
    ///     user-space stroke width/dash length into device pixel-space.
    /// </summary>
    /// <remarks>
    ///     A non-uniformly scaled or skewed CTM (whether from the base CTM's own independent
    ///     X/Y requested-size scaling, or from a user <c>cm</c>) makes "the" stroke width
    ///     ill-defined in device space; this phase uses the well-established
    ///     <c>sqrt(|det(CTM.Linear)|)</c> approximation (the same one most simple PDF/SVG
    ///     renderers use), a documented Phase 2 simplification rather than an exactly anisotropic
    ///     stroke.
    /// </remarks>
    private float DeviceScale() => MatrixScale(_gs.CurrentTransform);

    /// <summary>
    ///     Computes <paramref name="m"/>'s own geometric-mean scale factor (<c>sqrt(|det(m)|)</c>),
    ///     generically for an arbitrary matrix - not necessarily the current CTM. Extracted from
    ///     <see cref="DeviceScale"/> (which now simply forwards <see cref="GraphicsState.CurrentTransform"/>
    ///     to this method) so <c>PdfDocument.Patterns.Tiling.cs</c> can reuse the exact same
    ///     formula against a pattern-to-device transform, which is not generally equal to the
    ///     current CTM (see <c>PatternToDeviceTransform</c>'s own remarks), without duplicating
    ///     the determinant/sqrt computation.
    /// </summary>
    private static float MatrixScale(Matrix3x2 m)
    {
        var determinant = (m.M11 * m.M22) - (m.M12 * m.M21);
        return MathF.Sqrt(MathF.Abs(determinant));
    }

    /// <summary>
    ///     Computes the device-space (pixel) stroke width for the current graphics state's
    ///     user-space <see cref="GraphicsState.LineWidth"/>, applying <see cref="DeviceScale"/>
    ///     and one of two distinct floors depending on whether <see cref="GraphicsState.LineWidth"/>
    ///     is itself (effectively) zero.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///     A literal (or effectively-zero, within <see cref="ZeroLineWidthTolerance"/>) line width
    ///     means "the thinnest line that can be rendered at device resolution" per the PDF
    ///     specification's <c>w</c>-operator text - there is no user-space magnitude to preserve,
    ///     so this always returns the full-opacity, one-device-pixel
    ///     <see cref="MinimumDeviceLineWidth"/>, exactly matching this renderer's pre-fix
    ///     behavior for that case.
    ///     </para>
    ///     <para>
    ///     A genuinely positive <see cref="GraphicsState.LineWidth"/>, however, carries real
    ///     authorial intent about the stroke's visual weight - scaling it down to a sub-device-
    ///     pixel width (e.g. <c>0.25 w</c> at unit <see cref="DeviceScale"/>) is not degenerate,
    ///     it is simply a thin stroke that <see cref="Drawing.PathFiller"/>'s antialiased
    ///     scanline-coverage rasterizer is fully able to paint as a partially-transparent line of
    ///     its true device width. Forcing this case through the same one-pixel
    ///     <see cref="MinimumDeviceLineWidth"/> floor (the pre-fix behavior) made every sub-pixel
    ///     width paint as a full-opacity pixel indistinguishable from a literal <c>0 w</c> or a
    ///     true <c>1 w</c> stroke - the reported "hairline strokes drawn heavier than PDFium"
    ///     defect. This branch instead applies only <see cref="MinimumPositiveDeviceLineWidth"/>,
    ///     a numerical-safety floor far below any visually-meaningful width, so the scaled width
    ///     passes through unchanged in every realistic case.
    ///     </para>
    /// </remarks>
    private float DeviceLineWidth()
    {
        // A literal (or effectively-zero) user-space line width has no magnitude of its own to
        // preserve - the spec's "thinnest renderable line" rule applies, so this always floors to
        // one full, opaque device pixel regardless of DeviceScale.
        if (_gs.LineWidth <= ZeroLineWidthTolerance)
        {
            return MinimumDeviceLineWidth;
        }

        // A genuinely positive line width carries real visual intent - only clamp the numerically
        // tiny degenerate case, letting every realistic sub-pixel width paint with its true,
        // antialiased coverage instead of being forced up to full opacity.
        return MathF.Max(_gs.LineWidth * DeviceScale(), MinimumPositiveDeviceLineWidth);
    }

    /// <summary>
    ///     Computes the device-space (pixel) dash array for the current graphics state's
    ///     user-space <see cref="GraphicsState.DashArray"/>, applying <see cref="DeviceScale"/>.
    /// </summary>
    /// <returns>
    ///     The scaled dash array, or <see langword="null"/> when the current graphics state has
    ///     no dash pattern (a solid stroke).
    /// </returns>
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
    ///     Computes the device-space (pixel) dash phase for the current graphics state's
    ///     user-space <see cref="GraphicsState.DashPhase"/>, applying <see cref="DeviceScale"/>.
    /// </summary>
    private float ScaledDashPhase() => _gs.DashPhase * DeviceScale();

    /// <summary>
    ///     Validates that a subpath is currently open, throwing when a path-construction operator
    ///     that requires one (<c>l</c>/<c>c</c>/<c>v</c>/<c>y</c>; not <c>m</c>/<c>re</c>, which
    ///     each start their own subpath, nor <c>h</c>, which is a no-op rather than an error when
    ///     no subpath is open) is issued before the first <c>m</c>/<c>re</c>, or after a
    ///     preceding <c>h</c>/<c>re</c> without an intervening <c>m</c>/<c>re</c>.
    /// </summary>
    /// <exception cref="InvalidDataException">Thrown when no subpath is currently open.</exception>
    private void RequireOpenSubpath(string operatorName)
    {
        if (!_hasOpenSubpath)
        {
            throw new InvalidDataException(
                $"Operator '{operatorName}' requires an already-open subpath (a preceding 'm' or 're').");
        }
    }

    /// <summary>
    ///     Validates that <paramref name="operands"/> contains exactly <paramref name="count"/>
    ///     entries, for operators (such as the path-painting operators) that require an exact
    ///     operand count but no specific kind.
    /// </summary>
    /// <exception cref="InvalidDataException">
    ///     Thrown when <paramref name="operands"/> does not contain exactly <paramref name="count"/>
    ///     entries.
    /// </exception>
    private static void RequireOperandCount(IReadOnlyList<PdfObject> operands, string operatorName, int count)
    {
        if (operands.Count != count)
        {
            throw new InvalidDataException(
                $"Operator '{operatorName}' requires exactly {count} operand(s); got {operands.Count}.");
        }
    }
}
