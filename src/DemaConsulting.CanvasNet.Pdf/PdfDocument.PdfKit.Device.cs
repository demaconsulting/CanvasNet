using System.Numerics;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Drawing;
using DemaConsulting.CanvasNet.Geometry;
using Kit = DemaConsulting.PdfKit;
using KitObjects = DemaConsulting.PdfKit.Objects;
using Path = DemaConsulting.CanvasNet.Geometry.Path;

namespace DemaConsulting.CanvasNet.Pdf;

public sealed partial class PdfDocument
{
    /// <summary>
    ///     The thin <see cref="Kit.PdfContentDevice"/> that forwards every PdfKit event to the adapter
    ///     methods of the owning <see cref="PdfDocument"/>, which own the rasterizer state.
    /// </summary>
    /// <param name="owner">The document whose rasterizer paints the events.</param>
    private sealed class KitRenderDevice(PdfDocument owner) : Kit.PdfContentDevice
    {
        /// <inheritdoc />
        public override void BeginContent(in Kit.PdfContentScopeEvent e) => owner.KitBeginContent(in e);

        /// <inheritdoc />
        public override void EndContent(in Kit.PdfContentScopeEvent e) => owner.KitEndContent();

        /// <inheritdoc />
        public override void SaveState(in Kit.PdfStateEvent e) => owner.KitSaveState(in e);

        /// <inheritdoc />
        public override void RestoreState(in Kit.PdfStateEvent e) => owner.KitRestoreState(in e);

        /// <inheritdoc />
        public override void PaintPath(in Kit.PdfPathEvent e) => owner.KitPaintPath(in e);

        /// <inheritdoc />
        public override void Clip(in Kit.PdfClipEvent e) => owner.KitClip(in e);

        /// <inheritdoc />
        public override void ShowGlyph(in Kit.PdfGlyphEvent e) => owner.KitShowGlyph(in e);

        /// <inheritdoc />
        public override void PaintImage(in Kit.PdfImageEvent e) => owner.KitPaintImage(in e);

        /// <inheritdoc />
        public override void PaintShading(in Kit.PdfShadingEvent e) => owner.KitPaintShading(in e);

        /// <inheritdoc />
        public override void Operation(in Kit.PdfOperationEvent e) => owner.KitOnOperation(in e);

        /// <inheritdoc />
        public override void ReportIssue(Kit.PdfContentIssue issue) => owner.KitReportIssue(issue);
    }

    /// <summary>
    ///     Records a content issue. PdfKit tolerates malformed content and reports it; this class's contract
    ///     documents <see cref="InvalidDataException"/> for the issues below (a lexical error, a wrong operand
    ///     count or type, a missing named resource, or an exceeded nesting limit) and
    ///     <see cref="Codecs.UnsupportedImageFeatureException"/> for an undeclared pattern, shading or color
    ///     space, so those throw here. <c>gs</c> and everything it names stay lenient, as in the built-in path.
    /// </summary>
    private void KitReportIssue(Kit.PdfContentIssue issue)
    {
        KitIssues.Add(issue);
        var message = issue.Message;
        if (message.Contains("ExtGState", StringComparison.OrdinalIgnoreCase)
            || message.Contains("/SMask", StringComparison.Ordinal)
            || message.StartsWith("gs ", StringComparison.Ordinal)
            || message.Contains("of gs ", StringComparison.Ordinal))
        {
            return;
        }

        switch (issue.Kind)
        {
            case Kit.PdfContentIssueKind.MissingResource when message.Contains("Pattern named", StringComparison.Ordinal):
                throw new Codecs.UnsupportedImageFeatureException("pdf-pattern-not-declared", message);
            case Kit.PdfContentIssueKind.MissingResource when message.Contains("Shading named", StringComparison.Ordinal):
                throw new Codecs.UnsupportedImageFeatureException("pdf-shading-not-declared", message);
            case Kit.PdfContentIssueKind.MissingResource when message.Contains("ColorSpace named", StringComparison.Ordinal):
                throw new Codecs.UnsupportedImageFeatureException("pdf-colorspace-undeclared", message);
            case Kit.PdfContentIssueKind.FontError when message.Contains("before a font is selected", StringComparison.Ordinal):
            case Kit.PdfContentIssueKind.OperatorOutOfContext when message.Contains("no current point", StringComparison.Ordinal):
            case Kit.PdfContentIssueKind.SyntaxError:
            case Kit.PdfContentIssueKind.UnexpectedToken:
            case Kit.PdfContentIssueKind.OperandMismatch:
            case Kit.PdfContentIssueKind.StateDepthExceeded:
            case Kit.PdfContentIssueKind.RecursiveForm:
            case Kit.PdfContentIssueKind.RecursionDepthExceeded:
            case Kit.PdfContentIssueKind.MissingResource:
            case Kit.PdfContentIssueKind.UnreadableContent:
                throw new InvalidDataException($"[{issue.Kind}] {message}");
        }
    }

    /// <summary>
    ///     Validates the operands of the color operators exactly as the built-in interpreter does when it
    ///     executes them (an unsupported or malformed color space, a wrong component count, a bad pattern
    ///     operand): PdfKit reports an operation before it executes it, so the state is that before the
    ///     operator, which is the color space a <c>sc</c>/<c>scn</c> operand list must match.
    /// </summary>
    private void KitOnOperation(in Kit.PdfOperationEvent e)
    {
        if (_kitRun!.SkipDepth > 0)
        {
            return;
        }

        var name = e.Operation.Operator;
        switch (name)
        {
            case "cs" or "CS":
                _ = ResolveColorSpaceOperand([.. e.Operation.Operands.Select(ToCn)], name);
                break;
            case "sc" or "scn" or "SC" or "SCN":
                var space = ResolveKitColor(name is "sc" or "scn" ? e.State.FillColor : e.State.StrokeColor).Space;
                List<PdfObject> operands = [.. e.Operation.Operands.Select(ToCn)];
                if (space.Kind == PdfColorSpace.Family.Pattern)
                {
                    _ = ResolvePatternOperand(operands, name, space);
                }
                else
                {
                    _ = RequireColorComponents(operands, name, space);
                }

                break;
        }
    }

    /// <summary>Begins a content scope (the page, a Form, a Type 3 glyph procedure, or an operation list).</summary>
    private void KitBeginContent(in Kit.PdfContentScopeEvent e)
    {
        var run = _kitRun!;
        var frame = new KitScopeFrame
        {
            SavedClip = _gs.Clip,
            SavedResources = _resources,
            ClipStackBase = run.SavedClips.Count,
        };
        run.Frames.Push(frame);
        if (run.SkipDepth > 0)
        {
            run.SkipDepth++;
            return;
        }

        var nestedRoot = run.NestedRoot;
        run.NestedRoot = false;
        _resources = ToCn(e.Scope.Resources);

        // A page-level /Group is ignored, and a nested run's root is the group the caller already rendered into a layer.
        if (e.Scope.Kind == Kit.PdfContentScopeKind.Form && e.Scope.IsTransparencyGroup && !nestedRoot)
        {
            BeginKitGroup(in e, frame);
        }
    }

    /// <summary>
    ///     Begins a transparency group: like <see cref="DrawTransparencyGroup"/>, its content is painted onto
    ///     a scratch layer that is composited with the opacity, blend mode and soft mask of the invoking state
    ///     when the scope ends.
    /// </summary>
    private void BeginKitGroup(in Kit.PdfContentScopeEvent e, KitScopeFrame frame)
    {
        var run = _kitRun!;
        var invoking = e.InvokingState ?? e.State;
        var alpha = (float)Math.Clamp(invoking.FillAlpha, 0.0, 1.0);
        if (alpha <= 0f)
        {
            run.SkipDepth = 1;
            frame.StartedSkip = true;
            return;
        }

        _gs.CurrentTransform = ToMatrix(invoking.Transform);
        var form = ToCn(e.Scope.Stream);
        if (!TryGetGroupRegion(form, out var region))
        {
            run.SkipDepth = 1;
            frame.StartedSkip = true;
            return;
        }

        _gs.SoftMask = KitSoftMask(invoking.SoftMaskInfo);
        var mask = ActiveSoftMask();
        var target = _surface;
        var layer = RentLayer(target.Width, target.Height, region);
        frame.Group = new KitGroup
        {
            Target = target,
            Layer = layer,
            Region = region,
            Alpha = alpha,
            Mode = KitBlendMode(invoking.BlendMode),
            Mask = mask,
        };
        _surface = layer;
    }

    /// <summary>Ends a content scope: composites a group, and restores the clip and resources of the invoking scope.</summary>
    private void KitEndContent()
    {
        var run = _kitRun!;
        if (run.Frames.Count == 0)
        {
            return;
        }

        var frame = run.Frames.Pop();
        while (run.SavedClips.Count > frame.ClipStackBase)
        {
            run.SavedClips.Pop();
        }

        if (frame.Group is { } group)
        {
            _surface = group.Target;
            if (group.Mask is not null)
            {
                ApplyGsSoftMask(group.Mask, group.Layer, group.Region);
            }

            CompositeLayer(group.Layer, group.Target, group.Region, group.Alpha, group.Mode);
            ReturnLayer(group.Layer);
        }

        _gs.Clip = frame.SavedClip;
        _resources = frame.SavedResources;
        if (run.SkipDepth > 0)
        {
            run.SkipDepth--;
        }
    }

    /// <summary>Handles <c>q</c>: remembers the clip.</summary>
    private void KitSaveState(in Kit.PdfStateEvent e)
    {
        if (e.Stored)
        {
            _kitRun!.SavedClips.Push(_gs.Clip);
        }
    }

    /// <summary>Handles <c>Q</c> (and the unwinding at the end of a scope): restores the clip.</summary>
    private void KitRestoreState(in Kit.PdfStateEvent e)
    {
        var run = _kitRun!;
        if (e.Applied && run.SavedClips.Count > 0)
        {
            _gs.Clip = run.SavedClips.Pop();
        }
    }

    /// <summary>Paints a path (fill, stroke, or both); the path arrives in device space.</summary>
    private void KitPaintPath(in Kit.PdfPathEvent e)
    {
        if (_kitRun!.SkipDepth > 0 || (!e.Fill && !e.Stroke))
        {
            return;
        }

        KitSyncState(e.State);
        var path = ToCnPath(e.Path, e.Close);
        if (e.Fill)
        {
            PaintFill(path, e.FillRule == Kit.PdfFillRule.EvenOdd ? FillRule.EvenOdd : FillRule.NonZero);
        }

        if (e.Stroke)
        {
            PaintStroke(path);
        }
    }

    /// <summary>Intersects the clip with a path, a form's bounding box, or the glyphs of a text clip.</summary>
    private void KitClip(in Kit.PdfClipEvent e)
    {
        if (_kitRun!.SkipDepth > 0)
        {
            return;
        }

        Path path;
        var rule = FillRule.NonZero;
        if (e.Kind == Kit.PdfClipKind.Text)
        {
            var builder = new PathBuilder();
            foreach (var glyph in e.Glyphs ?? [])
            {
                AppendKitGlyphOutline(builder, glyph);
            }

            path = builder.Build();
        }
        else
        {
            path = ToCnPath(e.Path, close: false);
            rule = e.FillRule == Kit.PdfFillRule.EvenOdd ? FillRule.EvenOdd : FillRule.NonZero;

            // A form bounding box beyond the single-precision range is treated as absent, as in the built-in path.
            if (e.Kind == Kit.PdfClipKind.FormBoundingBox && !HasFiniteCoordinates(e.Path))
            {
                return;
            }
        }

        var mask = ClipMask.FromPathOrNull(path, rule, _surface.Width, _surface.Height);
        _gs.Clip = ClipMask.Combine(_gs.Clip, mask);
    }

    /// <summary>Paints an image XObject with the existing pixel decoders; inline images are not painted, as in the built-in path.</summary>
    private void KitPaintImage(in Kit.PdfImageEvent e)
    {
        if (_kitRun!.SkipDepth > 0)
        {
            return;
        }

        if (e.Stream is null || e.Operation?.IsInlineImage == true)
        {
            KitInlineImagesSkipped++;
            return;
        }

        KitSyncState(e.State);
        using var image = DecodeImageXObject(ToCn(e.Stream));
        PaintImageWithState(image);
    }

    /// <summary>Paints a shading (<c>sh</c>) within the current clip.</summary>
    private void KitPaintShading(in Kit.PdfShadingEvent e)
    {
        if (_kitRun!.SkipDepth > 0)
        {
            return;
        }

        KitSyncState(e.State);
        var shading = ToCn(e.Shading);
        PaintShadingObject(shading.Kind is PdfKind.Reference ? Resolve(shading) : shading);
    }

    /// <summary>Paints a glyph's outline; Type 3 glyph procedures arrive as their own content scope.</summary>
    private void KitShowGlyph(in Kit.PdfGlyphEvent e)
    {
        if (_kitRun!.SkipDepth > 0 || e.IsType3 || e.RenderingMode == Kit.PdfTextRenderingMode.Invisible)
        {
            return;
        }

        KitSyncState(e.State);
        var (font, glyphIndex) = ResolveKitGlyph(e);
        if (font is null)
        {
            return;
        }

        PaintOutlineGlyph(font, glyphIndex, ToMatrix(e.TextRenderingMatrix), accumulateTextClip: false);
    }

    /// <summary>Appends a glyph's device-space outline to <paramref name="builder"/> (for a text clip).</summary>
    private void AppendKitGlyphOutline(PathBuilder builder, in Kit.PdfGlyphEvent glyph)
    {
        if (glyph.IsType3)
        {
            return;
        }

        var (font, glyphIndex) = ResolveKitGlyph(glyph);
        if (font is null)
        {
            return;
        }

        var outline = font.GetGlyphOutline(glyphIndex);
        if (outline.Subpaths.Count > 0)
        {
            builder.AppendPath(outline, Matrix3x2.CreateScale(1f / font.UnitsPerEm) * ToMatrix(glyph.TextRenderingMatrix));
        }
    }

    /// <summary>Converts a PdfKit path (already in device space) to a rasterizer path.</summary>
    /// <param name="path">The PdfKit path.</param>
    /// <param name="close">Whether to close the last open subpath (the <c>s</c>/<c>b</c> operators).</param>
    private static Path ToCnPath(Kit.PdfPath? path, bool close)
    {
        var builder = new PathBuilder();
        var open = false;
        var start = Vector2.Zero;
        var current = Vector2.Zero;
        foreach (var segment in path?.Segments ?? [])
        {
            switch (segment.Kind)
            {
                case Kit.PdfPathSegmentKind.MoveTo:
                    start = current = ToVector(segment.Point1);
                    builder.MoveTo(start);
                    open = true;
                    break;

                case Kit.PdfPathSegmentKind.LineTo:
                    EnsureOpen(builder, ref open, current);
                    current = ToVector(segment.Point1);
                    builder.LineTo(current);
                    break;

                case Kit.PdfPathSegmentKind.CurveTo:
                    EnsureOpen(builder, ref open, current);
                    current = ToVector(segment.Point3);
                    builder.CubicBezierTo(ToVector(segment.Point1), ToVector(segment.Point2), current);
                    break;

                case Kit.PdfPathSegmentKind.ClosePath:
                    if (open)
                    {
                        builder.Close();
                        open = false;
                        current = start;
                    }

                    break;

                case Kit.PdfPathSegmentKind.Rectangle:
                    start = current = ToVector(segment.Point1);
                    builder.MoveTo(start);
                    builder.LineTo(ToVector(segment.Point2));
                    builder.LineTo(ToVector(segment.Point3));
                    builder.LineTo(ToVector(segment.Point4));
                    builder.Close();
                    open = false;
                    break;
            }
        }

        if (close && open)
        {
            builder.Close();
        }

        return builder.Build();
    }

    /// <summary>Starts a new subpath at the current point when a drawing segment follows a closed subpath (the PDF rule).</summary>
    private static void EnsureOpen(PathBuilder builder, ref bool open, Vector2 current)
    {
        if (!open)
        {
            builder.MoveTo(current);
            open = true;
        }
    }

    /// <summary>Converts a PdfKit point to a vector.</summary>
    private static Vector2 ToVector((double X, double Y) point) => new((float)point.X, (float)point.Y);

    /// <summary>Determines whether every point of a path is finite (and within the single-precision range) once narrowed to floats.</summary>
    private static bool HasFiniteCoordinates(Kit.PdfPath? path)
    {
        foreach (var segment in path?.Segments ?? [])
        {
            for (var i = 0; i < segment.PointCount; i++)
            {
                var point = ToVector(segment.GetPoint(i));
                if (!float.IsFinite(point.X) || !float.IsFinite(point.Y))
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>
    ///     Copies a PdfKit graphics state into the rasterizer's <see cref="_gs"/>: the CTM, stroke style,
    ///     opacities, blend mode, soft mask, colors (and patterns) and the text-rendering mode. The clip is
    ///     the adapter's own (PdfKit reports it as events).
    /// </summary>
    private void KitSyncState(Kit.PdfGraphicsState state)
    {
        var gs = _gs;
        gs.CurrentTransform = ToMatrix(state.Transform);
        gs.LineWidth = (float)state.LineWidth;
        gs.LineCap = state.LineCap switch
        {
            Kit.PdfLineCap.Round => LineCap.Round,
            Kit.PdfLineCap.ProjectingSquare => LineCap.Square,
            _ => LineCap.Butt,
        };
        gs.LineJoin = state.LineJoin switch
        {
            Kit.PdfLineJoin.Round => LineJoin.Round,
            Kit.PdfLineJoin.Bevel => LineJoin.Bevel,
            _ => LineJoin.Miter,
        };
        gs.MiterLimit = Math.Max((float)state.MiterLimit, 1f);
        if (state.Dash is { IsSolid: false } dash && dash.Lengths.Count > 0)
        {
            gs.DashArray = [.. dash.Lengths.Select(length => (float)length)];
            gs.DashPhase = (float)dash.Phase;
        }
        else
        {
            gs.DashArray = null;
            gs.DashPhase = 0f;
        }

        gs.FillAlpha = (float)Math.Clamp(state.FillAlpha, 0.0, 1.0);
        gs.StrokeAlpha = (float)Math.Clamp(state.StrokeAlpha, 0.0, 1.0);
        gs.BlendMode = KitBlendMode(state.BlendMode);
        gs.SoftMask = KitSoftMask(state.SoftMaskInfo);
        gs.RenderMode = (int)state.TextRenderingMode;

        var fill = ResolveKitColor(state.FillColor);
        gs.FillColorSpace = fill.Space;
        gs.FillColor = fill.Color;
        gs.FillPattern = fill.Pattern;
        var stroke = ResolveKitColor(state.StrokeColor);
        gs.StrokeColorSpace = stroke.Space;
        gs.StrokeColor = stroke.Color;
        gs.StrokePattern = stroke.Pattern;
    }

    /// <summary>Maps the <c>/BM</c> entry (a name, or an array of names of which the first recognized one applies).</summary>
    private static PdfBlendMode KitBlendMode(KitObjects.PdfObject? value)
    {
        switch (value)
        {
            case KitObjects.PdfName name:
                return ParseBlendMode(name.Value) ?? PdfBlendMode.Normal;
            case KitObjects.PdfArray names:
                foreach (var item in names)
                {
                    if (item is KitObjects.PdfName candidate && ParseBlendMode(candidate.Value) is { } mode)
                    {
                        return mode;
                    }
                }

                return PdfBlendMode.Normal;
            default:
                return PdfBlendMode.Normal;
        }
    }

    /// <summary>Creates (once) the rasterizer's soft mask for a PdfKit soft mask, with the CTM PdfKit captured at <c>gs</c>.</summary>
    private SoftMask? KitSoftMask(Kit.PdfSoftMask? softMask)
    {
        if (softMask is null)
        {
            return null;
        }

        if (!_kitSoftMasks.TryGetValue(softMask, out var box))
        {
            var dictionary = ToCn(softMask.Dictionary);
            box = new KitSoftMaskBox(
                dictionary.Kind == PdfKind.Dictionary
                    ? TryCreateSoftMask(dictionary, ToMatrix(softMask.Transform), _resources)
                    : null);
            _kitSoftMasks.Add(softMask, box);
        }

        return box.Mask;
    }

    /// <summary>
    ///     Resolves a PdfKit color state into the rasterizer's color space, color and pattern (cached per state:
    ///     PdfKit color states are immutable and shared).
    /// </summary>
    private KitColor ResolveKitColor(Kit.PdfColorState state)
    {
        if (_kitColors.TryGetValue(state, out var cached))
        {
            return cached;
        }

        var space = state.ColorSpace switch
        {
            null => PdfColorSpace.DeviceGray,
            KitObjects.PdfName name => ResolveColorSpaceByName(name.Value),
            var other => ResolveColorSpaceValue(ToCn(other)),
        };

        KitColor color;
        if (space.Kind == PdfColorSpace.Family.Pattern)
        {
            var pattern = state.Pattern is null ? null : ResolvePatternObject(ToCn(state.Pattern));
            Rgba32? tint = null;
            if (pattern is { Kind: ResolvedPattern.PatternKind.Tiling, PaintType: 2 } && space.PatternBase is { } baseSpace)
            {
                var components = KitComponents(state);
                if (components.Length == ComponentCount(baseSpace))
                {
                    tint = ColorFromComponents(baseSpace, components);
                }
            }

            color = new KitColor { Space = space, Color = tint ?? new Rgba32(0, 0, 0, 255), Pattern = pattern };
        }
        else
        {
            var components = KitComponents(state);
            if (components.Length != 0 && components.Length != ComponentCount(space))
            {
                throw new InvalidDataException(
                    $"A color in this color space requires {ComponentCount(space)} component(s); got {components.Length}.");
            }

            var value = components.Length == 0 ? InitialColor(space) : ColorFromComponents(space, components);
            color = new KitColor { Space = space, Color = value };
        }

        _kitColors.Add(state, color);
        return color;
    }

    /// <summary>Reads the numeric components of a PdfKit color state.</summary>
    private static double[] KitComponents(Kit.PdfColorState state) =>
        [.. state.Components.OfType<KitObjects.PdfNumber>().Select(number => number.ToDouble())];
}
