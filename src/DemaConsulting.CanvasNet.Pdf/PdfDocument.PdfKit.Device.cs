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
        public override void PaintPath(in Kit.PdfPathEvent e)
        {
            owner._kitBudget!.ChargePathSegments(e.Path.Segments.Count);
            owner.KitPaintPath(in e);
        }

        /// <inheritdoc />
        public override void Clip(in Kit.PdfClipEvent e)
        {
            owner._kitBudget!.ChargePathSegments(e.Path.Segments.Count);
            owner.KitClip(in e);
        }

        /// <inheritdoc />
        public override void ShowGlyph(in Kit.PdfGlyphEvent e)
        {
            owner._kitBudget!.ChargeGlyph();
            owner.KitChargeFont(e.Font);
            owner.KitShowGlyph(in e);
        }

        /// <inheritdoc />
        public override void PaintImage(in Kit.PdfImageEvent e)
        {
            owner._kitBudget!.ChargeImage();
            owner.KitPaintImage(in e);
        }

        /// <inheritdoc />
        public override void PaintShading(in Kit.PdfShadingEvent e)
        {
            owner._kitBudget!.ChargeShading();
            owner.KitPaintShading(in e);
        }

        /// <inheritdoc />
        public override void BeforeOperation(in Kit.PdfOperationEvent e) => owner._kitBudget!.ChargeOperation();

        /// <inheritdoc />
        public override void ReportIssue(Kit.PdfContentIssue issue) => owner.KitReportIssue(issue);
    }

    /// <summary>
    ///     Records a content issue. PdfKit tolerates malformed content (a lexical error, a wrong operand count
    ///     or type, a missing named resource, an unbalanced <c>Q</c>, an unreadable content stream, a
    ///     self-referencing form) and reports it, and so does this class: the issue is kept in
    ///     <see cref="ContentIssues"/> and rendering continues. Only an exhausted resource limit fails the
    ///     render, with <see cref="InvalidDataException"/>: more operations, glyphs, images, shadings or path
    ///     segments than the interpreter allows, graphics states or forms nested deeper than it allows, or a
    ///     content stream that expands beyond the decoded-size budget (a decompression bomb). Unreadable content
    ///     is a spent limit when the issue names a limit (<see cref="Kit.PdfContentIssue.LimitName"/>) or carries a
    ///     limit code (<see cref="Kit.PdfErrorCodes"/>), or, for the decoded-size budget, whose issue has neither,
    ///     when its message names a limit (see <see cref="IsDecodedSizeIssue"/>). The operation, glyph,
    ///     image, shading and path-segment limits also bound the whole render, not just one interpreter run
    ///     (see <see cref="KitBudget"/>).
    /// </summary>
    private void KitReportIssue(Kit.PdfContentIssue issue)
    {
        ContentIssues.Add(issue);
        switch (issue.Kind)
        {
            case Kit.PdfContentIssueKind.OperationLimitReached:
            case Kit.PdfContentIssueKind.StateDepthExceeded:
            case Kit.PdfContentIssueKind.RecursionDepthExceeded:
            case Kit.PdfContentIssueKind.UnreadableContent
                when issue.LimitName is not null || IsLimitCode(issue.Code) || IsDecodedSizeIssue(issue):
                throw new PdfRenderLimitException($"[{issue.Kind}] {issue.Message}");
        }
    }

    /// <summary>
    ///     Determines whether an unreadable-content issue reports the decoded-size budget being spent. PdfKit gives
    ///     that issue the generic code <see cref="Kit.PdfErrorCodes.ContentUnreadable"/> and no
    ///     <see cref="Kit.PdfContentIssue.LimitName"/> (only its message says that the limit is spent), so this is the
    ///     one place that still reads message text; it can go when PdfKit gives the issue a limit code.
    /// </summary>
    /// <param name="issue">The unreadable-content issue.</param>
    private static bool IsDecodedSizeIssue(Kit.PdfContentIssue issue) =>
        issue.Code == Kit.PdfErrorCodes.ContentUnreadable
        && issue.Message.Contains("limit", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    ///     Charges the content of a Form or Type 3 glyph procedure the run draws to the render budget, once per run
    ///     (PdfKit decodes and parses each stream once per run, even when it is drawn again and when it is skipped
    ///     for painting). The root of a nested run was charged by <see cref="RunKitNested"/> and the page by
    ///     <see cref="ExecutePage"/>.
    /// </summary>
    private void ChargeKitScopeContent(in Kit.PdfContentScopeEvent e, KitRunState run, bool nestedRoot)
    {
        if (!nestedRoot && e.Scope.Stream is { } stream && run.ChargedStreams.Add(stream))
        {
            _kitBudget!.ChargeContent(MeasureKitStream(stream));
        }
    }

    /// <summary>Begins a content scope (the page, a Form, a Type 3 glyph procedure, or an operation list).</summary>
    private void KitBeginContent(in Kit.PdfContentScopeEvent e)
    {
        var run = _kitRun!;
        var nestedRoot = run.NestedRoot;
        ChargeKitScopeContent(in e, run, nestedRoot);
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

        run.NestedRoot = false;

        // A soft mask in effect here was set by a `gs` of this scope or of one that encloses it, so the resources
        // still current (those of the invoking scope) are the ones its group inherits; remember them before the
        // Form's own resources replace them
        NoteKitSoftMaskScope(e.InvokingState?.SoftMask);
        NoteKitSoftMaskScope(e.State.SoftMask);
        _resources = ToCn(e.Scope.Resources);

        // (A nested run's root Form that has no /Resources of its own was given the invoking resources
        // before the run - see WithInheritedResources - so PdfKit and this class resolve the same names.)

        // A page-level /Group is ignored, and a nested run's root is the group the caller already rendered into a layer.
        if (e.Scope.Kind == Kit.PdfContentScopeKind.Form && e.Scope.IsTransparencyGroup && !nestedRoot)
        {
            BeginKitGroup(in e, frame);
        }
    }

    /// <summary>
    ///     Begins a transparency group: its content is painted onto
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

        // A group whose geometry cannot be read (a malformed /Matrix) is still painted, as plain content without
        // the isolation, opacity, blend mode and soft mask of a group: the content is what matters
        LayerRegion region;
        try
        {
            if (!TryGetGroupRegion(form, out region))
            {
                run.SkipDepth = 1;
                frame.StartedSkip = true;
                return;
            }
        }
        catch (Exception ex) when (IsReaderFailure(ex))
        {
            RecordSkipped("group", "a transparency group was painted without its group effects", ex);
            return;
        }

        _gs.SoftMask = KitSoftMask(invoking.SoftMask);
        var mask = ActiveSoftMask();
        var target = _surface;
        var layer = RentLayer(target.Width, target.Height, region);
        frame.Group = new KitGroup
        {
            Target = target,
            Layer = layer,
            Region = region,
            Alpha = alpha,
            Mode = KitBlendMode(invoking.RawBlendMode),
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
        if (e.IsStored)
        {
            _kitRun!.SavedClips.Push(_gs.Clip);
        }
    }

    /// <summary>Handles <c>Q</c> (and the unwinding at the end of a scope): restores the clip.</summary>
    private void KitRestoreState(in Kit.PdfStateEvent e)
    {
        var run = _kitRun!;
        if (e.IsApplied && run.SavedClips.Count > 0)
        {
            _gs.Clip = run.SavedClips.Pop();
        }
    }

    /// <summary>Paints a path (fill, stroke, or both); the path arrives in device space.</summary>
    private void KitPaintPath(in Kit.PdfPathEvent e)
    {
        if (_kitRun!.SkipDepth > 0 || (!e.IsFilled && !e.IsStroked))
        {
            return;
        }

        KitSyncState(e.State);
        var path = ToCnPath(e.Path, e.IsClosed);

        // A Pattern color space whose pattern could not be selected (an undeclared name, or an operand list
        // PdfKit rejected) paints nothing, as viewers do, rather than falling back to a flat color.
        if (e.IsFilled && !(_gs.FillColorSpace.Kind == PdfColorSpace.Family.Pattern && _gs.FillPattern is null))
        {
            PaintFill(path, e.FillRule == Kit.PdfFillRule.EvenOdd ? FillRule.EvenOdd : FillRule.NonZero);
        }

        if (e.IsStroked && !(_gs.StrokeColorSpace.Kind == PdfColorSpace.Family.Pattern && _gs.StrokePattern is null))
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
            var type3Shapes = new Dictionary<(Kit.PdfDocumentFont Font, int Code), Path?>();
            foreach (var glyph in e.Glyphs ?? [])
            {
                AppendKitGlyphOutline(builder, glyph, type3Shapes);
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

    /// <summary>
    ///     Paints an image XObject or an inline image with the existing pixel decoders, and a stencil mask (either kind)
    ///     with the fill paint (see <see cref="KitPaintStencil"/>). An inline image is bridged like an XObject (see
    ///     <see cref="BridgeInlineImage"/>) and its color space names resolve against the resources current where it is
    ///     drawn; an inline image has no soft mask, so an <c>/SMask</c> it carries is not consulted.
    /// </summary>
    private void KitPaintImage(in Kit.PdfImageEvent e)
    {
        if (_kitRun!.SkipDepth > 0)
        {
            return;
        }

        if (e.IsImageMask)
        {
            KitPaintStencil(in e);
            return;
        }

        KitSyncState(e.State);

        // An image that cannot be read is left out and the page carries on; the image owns its pixels while it is
        // painted, so it is released as soon as it has been drawn
        Surface image;
        try
        {
            // The names of an inline image's color space resolve against the resources of the content that draws it,
            // which are the ones current here (the page, a Form, a pattern cell or a Type 3 glyph procedure)
            image = DecodeImageXObject(e.Stream is null ? BridgeInlineImage(in e) : ToCn(e.Stream));
        }
        catch (Exception ex) when (IsReaderFailure(ex))
        {
            RecordSkipped("image", "an image was not drawn", ex);
            return;
        }

        using (image)
        {
            PaintImageWithState(image);
        }
    }

    /// <summary>Paints a shading (<c>sh</c>) within the current clip; a shading that cannot be read is left out.</summary>
    private void KitPaintShading(in Kit.PdfShadingEvent e)
    {
        if (_kitRun!.SkipDepth > 0)
        {
            return;
        }

        KitSyncState(e.State);
        try
        {
            var shading = ToCn(e.Shading);
            PaintShadingObject(shading.Kind is PdfKind.Reference ? Resolve(shading) : shading);
        }
        catch (Exception ex) when (IsReaderFailure(ex))
        {
            RecordSkipped("shading", "a shading was not drawn", ex);
        }
    }

    /// <summary>
    ///     Paints a glyph's outline; Type 3 glyph procedures arrive as their own content scope. A glyph whose font or
    ///     outline cannot be read is left out.
    /// </summary>
    private void KitShowGlyph(in Kit.PdfGlyphEvent e)
    {
        if (_kitRun!.SkipDepth > 0 || e.IsType3 || e.RenderingMode == Kit.PdfTextRenderingMode.Invisible)
        {
            return;
        }

        KitSyncState(e.State);
        try
        {
            var (font, glyphIndex) = ResolveKitGlyph(e);
            if (font is null)
            {
                return;
            }

            PaintOutlineGlyph(font, glyphIndex, ToMatrix(e.TextRenderingMatrix));
        }
        catch (Exception ex) when (IsReaderFailure(ex))
        {
            RecordSkipped("font", $"a glyph of font '{e.Font?.BaseFontName}' was not drawn", ex);
        }
    }

    /// <summary>
    ///     Appends a glyph's device-space outline to <paramref name="builder"/> (for a text clip); a glyph that cannot be
    ///     read adds nothing. A Type 3 glyph contributes the shapes its glyph procedure fills.
    /// </summary>
    /// <param name="builder">The clip path being built.</param>
    /// <param name="glyph">The glyph.</param>
    /// <param name="type3Shapes">The shapes of the Type 3 glyphs met so far in this clip, so a glyph shown again is not run again.</param>
    private void AppendKitGlyphOutline(
        PathBuilder builder,
        in Kit.PdfGlyphEvent glyph,
        Dictionary<(Kit.PdfDocumentFont Font, int Code), Path?> type3Shapes)
    {
        if (glyph.IsType3)
        {
            AppendKitType3Outline(builder, glyph, type3Shapes);
            return;
        }

        try
        {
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
        catch (Exception ex) when (IsReaderFailure(ex))
        {
            RecordSkipped("font", $"a glyph of font '{glyph.Font?.BaseFontName}' was left out of a text clip", ex);
        }
    }

    /// <summary>
    ///     Appends the shapes a Type 3 glyph's procedure fills to a text clip (ISO 32000-2 9.3.6: the glyph's painted
    ///     area is what clips). PdfKit does not run the procedure of a glyph that only clips (mode 7) and has already
    ///     run it for painting in the other clip modes, so it is run here against a device that collects the filled
    ///     paths instead of painting them. The shape is collected once in text space (the font matrix applied) and
    ///     placed by each glyph's text rendering matrix.
    /// </summary>
    private void AppendKitType3Outline(
        PathBuilder builder,
        in Kit.PdfGlyphEvent glyph,
        Dictionary<(Kit.PdfDocumentFont Font, int Code), Path?> type3Shapes)
    {
        if (glyph.Font is not { } font)
        {
            return;
        }

        if (!type3Shapes.TryGetValue((font, glyph.CharacterCode), out var shape))
        {
            shape = CollectKitType3Shape(font, glyph.CharacterCode);
            type3Shapes.Add((font, glyph.CharacterCode), shape);
        }

        if (shape is { Subpaths.Count: > 0 })
        {
            builder.AppendPath(shape, ToMatrix(glyph.TextRenderingMatrix));
        }
    }

    /// <summary>
    ///     Runs a Type 3 glyph's procedure and collects the paths it fills, in text space; <see langword="null"/> when
    ///     the font has no procedure for the code or the procedure cannot be read (noted).
    /// </summary>
    private Path? CollectKitType3Shape(Kit.PdfDocumentFont font, int code)
    {
        var procedure = font.GetType3CharProc(code);
        if (procedure is null)
        {
            return null;
        }

        // The procedure uses the font's resources, or else those of the content that shows the glyph
        var resources = font.Type3Resources ?? ToKitDictionary(_resources);
        var run = WithResources(procedure, resources);
        var collector = new KitClipCollector(this);
        try
        {
            _kitBudget!.ChargeContent(MeasureKitStream(procedure));
            var interpreter = new Kit.PdfContentInterpreter(collector, _kitBudget.Remaining(), _kitCache);
            interpreter.RunForm(run, _kit, font.FontMatrix);
        }
        catch (Kit.PdfException ex)
        {
            var mapped = MapKitRenderException(ex);
            if (!IsReaderFailure(mapped))
            {
                throw mapped;
            }

            RecordSkipped("font", $"a Type 3 glyph of font '{font.BaseFontName}' was left out of a text clip", mapped);
            return null;
        }

        return collector.Build();
    }

    /// <summary>
    ///     The device that collects the filled shapes of a Type 3 glyph procedure for a text clip: it paints nothing, only
    ///     keeps the paths of fills and charges the work to the render budget like the painting device does.
    /// </summary>
    /// <param name="owner">The document whose budget is charged and which receives the content issues.</param>
    private sealed class KitClipCollector(PdfDocument owner) : Kit.PdfContentDevice
    {
        private readonly PathBuilder _builder = new();

        /// <summary>Builds the collected shape.</summary>
        internal Path Build() => _builder.Build();

        /// <inheritdoc />
        public override void PaintPath(in Kit.PdfPathEvent e)
        {
            owner._kitBudget!.ChargePathSegments(e.Path.Segments.Count);
            if (e.IsFilled)
            {
                _builder.AppendPath(ToCnPath(e.Path, e.IsClosed), Matrix3x2.Identity);
            }
        }

        /// <inheritdoc />
        public override void ShowGlyph(in Kit.PdfGlyphEvent e) => owner._kitBudget!.ChargeGlyph();

        /// <inheritdoc />
        public override void PaintImage(in Kit.PdfImageEvent e) => owner._kitBudget!.ChargeImage();

        /// <inheritdoc />
        public override void PaintShading(in Kit.PdfShadingEvent e) => owner._kitBudget!.ChargeShading();

        /// <inheritdoc />
        public override void BeforeOperation(in Kit.PdfOperationEvent e) => owner._kitBudget!.ChargeOperation();

        /// <inheritdoc />
        public override void ReportIssue(Kit.PdfContentIssue issue) => owner.KitReportIssue(issue);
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
        gs.BlendMode = KitBlendMode(state.RawBlendMode);
        gs.SoftMask = KitSoftMask(state.SoftMask);
        gs.RenderMode = (int)state.TextRenderingMode;

        var fill = ResolveKitColor(state.FillColor);
        gs.FillColorSpace = fill.Space;
        gs.FillColor = fill.Color;
        gs.FillPattern = fill.Pattern;
        gs.FillPaintable = fill.Paintable;
        var stroke = ResolveKitColor(state.StrokeColor);
        gs.StrokeColorSpace = stroke.Space;
        gs.StrokeColor = stroke.Color;
        gs.StrokePattern = stroke.Pattern;
        gs.StrokePaintable = stroke.Paintable;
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

    /// <summary>
    ///     Remembers the resources in effect when a soft mask is first met, unless that is already known. The soft
    ///     mask is set by <c>gs</c> in some scope, and its group inherits that scope's resources (when it has none of its
    ///     own); a Form entered afterwards has resources of its own, which must not stand in for them.
    /// </summary>
    /// <param name="softMask">The soft mask in effect, or <see langword="null"/> when there is none.</param>
    private void NoteKitSoftMaskScope(Kit.PdfSoftMask? softMask)
    {
        if (softMask is not null && !_kitSoftMaskScopes.TryGetValue(softMask, out _))
        {
            _kitSoftMaskScopes.Add(softMask, new KitSoftMaskScope(_resources));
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
            // The mask group inherits the resources in effect where the mask was set, not those of a Form entered
            // since (see NoteKitSoftMaskScope)
            NoteKitSoftMaskScope(softMask);
            var setIn = _kitSoftMaskScopes.TryGetValue(softMask, out var scope) ? scope.Resources : _resources;
            var current = _resources;
            _resources = setIn;

            // A soft mask whose dictionary cannot be read is ignored: the content it would have limited is painted
            // as if no mask were set (a soft mask has no other fallback; the specification gives none)
            SoftMask? created = null;
            try
            {
                var dictionary = ToCn(softMask.Dictionary);
                if (dictionary.Kind == PdfKind.Dictionary)
                {
                    created = TryCreateSoftMask(dictionary, ToMatrix(softMask.Transform), setIn);
                }

                if (created is null)
                {
                    RecordMalformed(
                        "soft-mask",
                        "a soft mask was ignored and the content was painted as if no mask were set",
                        "the soft-mask dictionary has no usable /S (Luminosity or Alpha) and /G (a Form XObject)");
                }
            }
            catch (Exception ex) when (IsReaderFailure(ex))
            {
                RecordSkipped("soft-mask", "a soft mask was ignored and the content was painted as if no mask were set", ex);
            }
            finally
            {
                _resources = current;
            }

            box = new KitSoftMaskBox(created);
            _kitSoftMasks.Add(softMask, box);
        }

        return box.Mask;
    }

    /// <summary>
    ///     Resolves a PdfKit color state into the rasterizer's color space, color and pattern (cached per state:
    ///     PdfKit color states are immutable and shared). Whatever cannot be read degrades instead of failing:
    ///     a color space that cannot be read is replaced by the device space with the same number of components
    ///     (<see cref="FallbackKitColor"/>); a pattern that cannot be read is dropped, so painting with it paints
    ///     nothing; a color a tint transform cannot convert paints nothing.
    /// </summary>
    private KitColor ResolveKitColor(Kit.PdfColorState state)
    {
        if (_kitColors.TryGetValue(state, out var cached))
        {
            return cached;
        }

        // The color space first: when it cannot be read, a device space of the same component count stands in
        PdfColorSpace space;
        try
        {
            space = state.RawColorSpace switch
            {
                null => PdfColorSpace.DeviceGray,
                KitObjects.PdfName name => ResolveColorSpaceByName(name.Value),
                var other => ResolveColorSpaceValue(ToCn(other)),
            };
        }
        catch (Exception ex) when (IsReaderFailure(ex))
        {
            var fallback = FallbackKitColor(state, ex);
            _kitColors.Add(state, fallback);
            return fallback;
        }

        KitColor color;
        if (space.Kind == PdfColorSpace.Family.Pattern)
        {
            // A pattern that cannot be read is dropped (the space stays a pattern space, so nothing is painted
            // with it, as for a pattern that was never selected)
            ResolvedPattern? pattern = null;
            Rgba32? tint = null;
            try
            {
                pattern = state.Pattern is null ? null : ResolvePatternObject(ToCn(state.Pattern));
                if (pattern is { Kind: ResolvedPattern.PatternKind.Tiling, PaintType: 2 } && space.PatternBase is { } baseSpace)
                {
                    var components = KitComponents(state);
                    if (components.Length == ComponentCount(baseSpace))
                    {
                        tint = ColorFromComponents(baseSpace, components);
                    }
                }
            }
            catch (Exception ex) when (IsReaderFailure(ex))
            {
                RecordSkipped("pattern", "a pattern was not painted", ex);
                pattern = null;
                tint = null;
            }

            color = new KitColor { Space = space, Color = tint ?? new Rgba32(0, 0, 0, 255), Pattern = pattern };
        }
        else
        {
            var components = KitComponents(state);

            // A component count that does not match the color space is a malformed operand list that PdfKit
            // tolerates: the color space's initial color applies instead. A color the space cannot convert (a
            // tint transform that fails when evaluated) leaves nothing to paint with, so painting is skipped.
            try
            {
                var value = components.Length == 0 || components.Length != ComponentCount(space)
                    ? InitialColor(space)
                    : ColorFromComponents(space, components);
                color = new KitColor { Space = space, Color = value };
            }
            catch (Exception ex) when (IsReaderFailure(ex))
            {
                RecordSkipped("color-space", "painting with a color a color space could not convert was skipped", ex);
                color = new KitColor { Space = space, Color = new Rgba32(0, 0, 0, 255), Paintable = false };
            }
        }

        _kitColors.Add(state, color);
        return color;
    }

    /// <summary>
    ///     Builds the color that stands in for a color space that could not be read: the device space with the same
    ///     number of components as the color has (1 gray, 3 RGB, 4 CMYK) when the unreadable space is one whose
    ///     components are device-like (an <c>ICCBased</c> or <c>CalGray</c>/<c>CalRGB</c> space, or one that is
    ///     not known at all), or, when there is no such space (no components, or another count) or the components are not
    ///     colors (a palette index of <c>Indexed</c>, the tints of <c>Separation</c>/<c>DeviceN</c>, the <c>Lab</c>
    ///     axes), a color that paints nothing, because there is no honest default to paint with: a tint of 1 read as
    ///     gray would be white instead of full ink.
    /// </summary>
    /// <param name="state">The PdfKit color state whose color space failed.</param>
    /// <param name="exception">The reader failure, for the note.</param>
    private KitColor FallbackKitColor(Kit.PdfColorState state, Exception exception)
    {
        var components = KitComponents(state);
        PdfColorSpace? device = components.Length switch
        {
            1 => PdfColorSpace.DeviceGray,
            3 => PdfColorSpace.DeviceRGB,
            4 => PdfColorSpace.DeviceCMYK,
            _ => null,
        };

        if (device is null || ColorSpaceFamilyOf(state.RawColorSpace) is "Indexed" or "Separation" or "DeviceN" or "Lab" or "Pattern")
        {
            RecordSkipped("color-space", "painting with a color in a color space that could not be read was skipped", exception);
            return new KitColor { Space = PdfColorSpace.DeviceGray, Color = new Rgba32(0, 0, 0, 255), Paintable = false };
        }

        RecordSkipped("color-space", $"a color space that could not be read was replaced by {device.Kind}", exception);
        return new KitColor { Space = device, Color = ColorFromComponents(device, components) };
    }

    /// <summary>
    ///     Gets the family name (<c>Indexed</c>, <c>ICCBased</c>, ...) of a color space as the content stream selected
    ///     it: the first element of an array, or, for a name that is not a device space, the first element of the
    ///     array the current resources declare under that name.
    /// </summary>
    /// <param name="colorSpace">The PdfKit color space value of the color state.</param>
    /// <returns>The family name, or <see langword="null"/> when it cannot be told (a device name, an undeclared name).</returns>
    private string? ColorSpaceFamilyOf(KitObjects.PdfObject? colorSpace)
    {
        try
        {
            var value = colorSpace is KitObjects.PdfName name && name.Value is not ("DeviceGray" or "DeviceRGB" or "DeviceCMYK")
                ? TryResolve(TryResolve(_resources?.Get("ColorSpace"))?.Get(name.Value))
                : ToCn(colorSpace);
            return value is { Kind: PdfKind.Array, Items.Count: > 0 } && TryResolve(value.Items[0]) is { Kind: PdfKind.Name } first
                ? first.Text
                : null;
        }
        catch (Exception ex) when (IsReaderFailure(ex))
        {
            return null;
        }
    }

    /// <summary>Reads the numeric components of a PdfKit color state.</summary>
    private static double[] KitComponents(Kit.PdfColorState state) =>
        [.. state.Components.OfType<KitObjects.PdfNumber>().Select(number => number.ToDouble())];
}
