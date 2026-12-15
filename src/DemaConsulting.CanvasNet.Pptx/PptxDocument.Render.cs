using System.Numerics;
using System.Xml.Linq;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Charts;
using Path = DemaConsulting.CanvasNet.Geometry.Path;

namespace DemaConsulting.CanvasNet.Pptx;

/// <summary>
///     Implements the <see cref="PptxDocument"/> public, slide-level rendering API: walks a
///     slide's full, internally-resolved shape tree in document order, threading an accumulating
///     <see cref="Matrix3x2"/> transform through nested <c>&lt;p:grpSp&gt;</c> groups, and
///     dispatches each leaf node kind to the already-verified resolvers/painters. Also paints the
///     slide's own (or, failing that, its layout's/master's) <c>&lt;p:bg&gt;</c> background fill
///     before the shape-tree walk.
/// </summary>
public sealed partial class PptxDocument
{
    /// <summary>
    ///     The per-render, per-owning-part state threaded unchanged through every
    ///     <see cref="RenderNode"/> recursion.
    /// </summary>
    /// <param name="OwnerPartPath">
    ///     The part path that owns the node (the slide's, layout's, or master's own part path) -
    ///     OPC relationships are part-scoped, so an embedded-image relationship resolves against
    ///     the <em>owning</em> part's own <c>.rels</c> file.
    /// </param>
    /// <param name="Layout">The slide's own resolved layout, consulted for placeholder-property inheritance.</param>
    /// <param name="Master">The slide's own resolved master, consulted for placeholder-property inheritance.</param>
    /// <param name="Theme">The slide's own resolved theme, consulted for color/font resolution.</param>
    /// <param name="ColorMap">
    ///     The slide's own effective color map (see <see cref="ResolveEffectiveColorMap"/>) -
    ///     consulted whenever a resolved fill/line/text color declares an
    ///     <c>&lt;a:schemeClr val="bg1"/&gt;</c>-shaped token.
    /// </param>
    /// <param name="RenderImages">
    ///     The calling render call's own call-local picture-tracking list - see
    ///     <see cref="ResolveAndTrackPictureSurface"/>.
    /// </param>
    /// <param name="SlideNumber">
    ///     The slide's own 1-based slide number, substituted into any
    ///     <c>&lt;a:fld type="slidenum"&gt;</c> field - see <see cref="SubstituteSlideNumberField"/>.
    /// </param>
    /// <param name="SvgBudget">
    ///     The render call's own render-wide SVG picture work budget (see
    ///     <see cref="DefaultSvgPictureBudgetPixels"/>).
    /// </param>
    private readonly record struct NodeRenderContext(
        string OwnerPartPath,
        PptxLayout Layout,
        PptxMaster Master,
        PptxTheme Theme,
        PptxColorMap ColorMap,
        List<Surface> RenderImages,
        int SlideNumber,
        SvgPictureBudget SvgBudget);

    /// <summary>
    ///     Renders the specified slide into a new <see cref="Surface"/> of the given dimensions,
    ///     walking the slide's full shape tree in document
    ///     order and painting each recognized shape kind (see the <see cref="PptxDocument"/>
    ///     class remarks for this dispatch summary).
    /// </summary>
    /// <param name="slideIndex">The zero-based index of the slide to render.</param>
    /// <param name="width">The width of the rendered surface, in pixels.</param>
    /// <param name="height">The height of the rendered surface, in pixels.</param>
    /// <param name="options">
    ///     Optional slide-rendering configuration. When <see langword="null"/> (the default),
    ///     <see cref="PptxRenderOptions.Default"/> is used, which clears the surface to opaque
    ///     white before the slide's shape tree is painted.
    /// </param>
    /// <returns>
    ///     A new <see cref="Surface"/> of the requested <paramref name="width"/> x
    ///     <paramref name="height"/>, painted with the slide's interpreted shape tree. The surface
    ///     is first cleared to <paramref name="options"/>'s
    ///     <see cref="PptxRenderOptions.BackgroundColor"/> (opaque white by default); the slide's
    ///     own <c>&lt;p:cSld&gt;/&lt;p:bg&gt;</c> background fill (falling back to its layout's,
    ///     then its master's, own <c>&lt;p:bg&gt;</c>) is then painted across the full slide, before
    ///     any shape is walked, so slide content continues to draw on top of it; when none of
    ///     slide/layout/master declare a <c>&lt;p:bg&gt;</c> at all, <paramref name="options"/>'s
    ///     <see cref="PptxRenderOptions.BackgroundColor"/> remains the only background a slide
    ///     with an empty shape tree renders as. Pass
    ///     <c>new PptxRenderOptions { BackgroundColor = new Rgba32(0, 0, 0, 0) }</c> to reproduce a
    ///     fully transparent fallback background.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     Thrown when <paramref name="slideIndex"/> is negative or greater than or equal to
    ///     <see cref="SlideCount"/>, or when <paramref name="width"/>/<paramref name="height"/> is
    ///     outside <see cref="Surface"/>'s own valid dimension range (propagated, unwrapped, from
    ///     the <see cref="Surface(int, int)"/> constructor).
    /// </exception>
    /// <exception cref="System.IO.InvalidDataException">
    ///     Thrown when the slide, its layout/master/theme relationship chain, or any shape's own
    ///     DrawingML (<c>&lt;a:xfrm&gt;</c>, <c>&lt;a:prstGeom&gt;</c>/<c>&lt;a:custGeom&gt;</c>,
    ///     <c>&lt;a:solidFill&gt;</c>/<c>&lt;a:gradFill&gt;</c>, <c>&lt;p:txBody&gt;</c>, a
    ///     <c>&lt;p:pic&gt;</c>'s embedded image relationship, or an <c>&lt;a:tbl&gt;</c>) is
    ///     malformed - propagated unchanged from the Phase 1b-1e resolvers this method dispatches
    ///     to - including a <c>&lt;p:pic&gt;</c>'s own
    ///     <c>&lt;a:prstGeom&gt;</c>/<c>&lt;a:custGeom&gt;</c> clip geometry, propagated unchanged
    ///     exactly as it already propagates for an
    ///     auto-shape's own geometry.
    /// </exception>
    /// <exception cref="PptxUnsupportedFeatureException">
    ///     Thrown when a shape declares a well-formed-but-unsupported DrawingML construct -
    ///     propagated unchanged from the Phase 1b-1e resolvers this method dispatches to: an
    ///     unsupported <c>&lt;a:prstGeom&gt;</c> preset (including on a <c>&lt;p:pic&gt;</c>'s own
    ///     clip geometry), a pattern fill or a radial/path gradient, or
    ///     an unsupported picture condition (a linked, non-embedded image, or an unsupported
    ///     raster image format). A slide's own EMF/WMF picture is the exception: it is skipped
    ///     (and reported via <see cref="PptxRenderOptions.OnUnsupportedPictureSkipped"/>) unless
    ///     <see cref="PptxRenderOptions.StrictUnsupportedPictures"/> is set.
    /// </exception>
    /// <exception cref="ObjectDisposedException">Thrown when this document has been disposed.</exception>
    /// <remarks>
    ///     <para>
    ///         A shape (placeholder or freeform), picture, or graphic-frame whose fully-resolved
    ///         geometry element declares no <c>&lt;a:xfrm&gt;</c> anywhere in its own ancestry is
    ///         <strong>skipped silently</strong>, not treated as an error - a position-less shape
    ///         genuinely cannot be rendered (yet is not malformed), a construct this tolerates, mirroring
    ///         the shape-tree walk's own established "tolerant tree walk" precedent.
    ///     </para>
    ///     <para>
    ///         A nested table, table auto-sizing/banding, group-level style cascading, and picture
    ///         effects/shadows are not rendered this phase. Background-fill fidelity is: solid and
    ///         theme-indexed <c>&lt;p:bgRef&gt;</c> fills, full; linear gradient, best-effort;
    ///         picture background fill, full; pattern background fill, full for a covered preset
    ///         subset, since <c>ResolveFill</c> is shared across every fill context. Connector
    ///         (<c>&lt;p:cxnSp&gt;</c>) line rendering is also supported.
    ///     </para>
    /// </remarks>
    public Surface Render(int slideIndex, int width, int height, PptxRenderOptions? options = null)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (slideIndex < 0 || slideIndex >= _slidePartPaths.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(slideIndex), slideIndex, "Slide index is out of range.");
        }

        // PowerPoint's own 1-based slide number: the deck's zero-based slideIndex plus one. This
        // is threaded, unchanged, through every RenderNode/RenderShape call below so RenderShape
        // can substitute it into any <a:fld type="slidenum"> field it encounters (see
        // SubstituteSlideNumberField) - see this file's own Phase 2 Follow-Up design section.
        var slideNumber = slideIndex + 1;

        var surface = new Surface(width, height);

        // Render-time-only picture Surfaces decoded by this single call (via
        // ResolveAndTrackPictureSurface - background/shape/connector fills, and the direct
        // <p:pic> picture-shape case) are tracked in this call-local list, threaded explicitly
        // through every recursive RenderNode/RenderShape/RenderPicture/RenderConnector call rather
        // than a shared instance field - a field would be silently corrupted (and disposed images
        // used-after-dispose, or leaked entirely) by two Render calls on the same PptxDocument
        // racing concurrently on separate threads. Unlike the table-cell <a:blipFill> path (see
        // ResolveAndOwnPictureSurface), every picture in this list is created fresh within, and
        // painted fully by the end of, this one call - never stored in a cached slide/layout/
        // master shape tree - so it is always safe to dispose every entry in the finally block
        // below.
        var renderImages = new List<Surface>();
        var svgBudget = new SvgPictureBudget(options?.SvgPictureBudgetPixels ?? DefaultSvgPictureBudgetPixels, options?.SvgPictureRendered);
        try
        {
            surface.Clear((options ?? PptxRenderOptions.Default).BackgroundColor);

            var slide = GetSlide(slideIndex);
            var layout = GetLayout(slide.LayoutPartPath);
            var master = GetMaster(layout.MasterPartPath);
            var theme = GetTheme(master.ThemePartPath);

            var baseTransform = Matrix3x2.CreateScale(width / (float)SlideSize.WidthEmu, height / (float)SlideSize.HeightEmu);

            var colorMap = ResolveEffectiveColorMap(slide.ClrMapOvr, layout.ClrMapOvr, master.ColorMap);

            var backgroundFill = ResolveSlideBackgroundFill(
                slide.Background, layout.Background, master.Background, theme, SlideSize.WidthEmu, SlideSize.HeightEmu,
                new BackgroundContext
                {
                    ColorMap = colorMap,
                    SlideResolveBlipImage = blip => ResolveAndTrackPictureSurface(slide.PartPath, blip, renderImages),
                    LayoutResolveBlipImage = blip => ResolveAndTrackPictureSurface(layout.PartPath, blip, renderImages),
                    MasterResolveBlipImage = blip => ResolveAndTrackPictureSurface(master.PartPath, blip, renderImages),
                });
            if (backgroundFill is not null)
            {
                var backgroundPath = Path.Rectangle(0, 0, SlideSize.WidthEmu, SlideSize.HeightEmu).Transform(baseTransform);
                FillPaintComposingLocalTransform(surface, backgroundPath, backgroundFill, baseTransform);
            }

            // Phase 2 Follow-Up: paint the master's, then the layout's, own non-placeholder
            // decorative shapes (pictures, autoshapes, groups, freeform shapes) before the slide's
            // own shape tree, so paint order becomes background -> master decoration -> layout
            // decoration -> slide content (each later tier painting on top of the earlier ones). Each
            // walk's own owner part path (not the slide's) is threaded through so a master/layout-
            // owned <p:pic>'s embedded-image relationship resolves against its own .rels file, not
            // the slide's. skipPlaceholderShapes: true means a master/layout's own placeholder shapes
            // (its "Click to edit..." prompt content) are never painted directly - only their
            // non-placeholder siblings are.
            foreach (var node in master.ShapeTree)
            {
                RenderNode(surface, node, new NodeRenderContext(master.PartPath, layout, master, theme, colorMap, renderImages, slideNumber, svgBudget), baseTransform, skipPlaceholderShapes: true, options: options);
            }

            foreach (var node in layout.ShapeTree)
            {
                RenderNode(surface, node, new NodeRenderContext(layout.PartPath, layout, master, theme, colorMap, renderImages, slideNumber, svgBudget), baseTransform, skipPlaceholderShapes: true, options: options);
            }

            foreach (var node in slide.ShapeTree)
            {
                RenderNode(surface, node, new NodeRenderContext(slide.PartPath, layout, master, theme, colorMap, renderImages, slideNumber, svgBudget), baseTransform, options: options);
            }

            return surface;
        }
        catch
        {
            // Dispose the partially-rendered surface only on the exceptional path - a failure
            // part-way through the slide/layout/master/shape walk must not leak the (potentially
            // large) pixel buffer until the next GC. The surface is still returned, undisposed, on
            // the normal successful-return path above since ownership transfers to the caller.
            surface.Dispose();
            throw;
        }
        finally
        {
            // Every picture Surface decoded by ResolveAndTrackPictureSurface during this single
            // call (background/shape/connector fills, and the direct <p:pic> picture-shape case)
            // is render-time-only - already fully painted onto surface above (or never reached, on
            // the exceptional path) and never stored anywhere the caller or a cached slide/layout/
            // master shape tree can reach it afterward - so it is always safe, and necessary, to
            // dispose each one here rather than leaking it until the next GC. This is distinct
            // from the <a:tcPr>/<a:blipFill> table-cell picture path (see
            // ResolveAndOwnPictureSurface), whose resolved Surfaces are cached inside the
            // master/layout/slide's own cached shape tree and reused by later Render calls, so
            // those are instead owned and disposed by Dispose.
            foreach (var image in renderImages)
            {
                image.Dispose();
            }
        }
    }

    /// <summary>
    ///     Renders the specified slide at a given resolution, preserving the slide's own aspect
    ///     ratio.
    /// </summary>
    /// <remarks>
    ///     A convenience wrapper over <see cref="Render(int, int, int, PptxRenderOptions?)"/> for
    ///     the common case of wanting undistorted, uniformly-scaled output: this overload reads
    ///     <see cref="SlideSize"/> (in EMU, 914,400 EMU/inch), scales both dimensions by
    ///     <paramref name="dpi"/> / 914400, and rounds to the nearest pixel before delegating to
    ///     <see cref="Render(int, int, int, PptxRenderOptions?)"/>. Callers needing independent
    ///     X/Y scaling (for example, non-square pixels, or a specific pixel size regardless of
    ///     aspect ratio) should call <see cref="Render(int, int, int, PptxRenderOptions?)"/>
    ///     directly instead.
    /// </remarks>
    /// <param name="slideIndex">The zero-based index of the slide to render.</param>
    /// <param name="dpi">The resolution to render at, in dots (pixels) per inch.</param>
    /// <param name="options">
    ///     Optional slide-rendering configuration, forwarded unchanged to
    ///     <see cref="Render(int, int, int, PptxRenderOptions?)"/>. When <see langword="null"/>
    ///     (the default), <see cref="PptxRenderOptions.Default"/> is used, which clears the
    ///     surface to opaque white before the slide's shape tree is painted.
    /// </param>
    /// <returns>
    ///     A new <see cref="Surface"/> sized to the slide's aspect ratio at <paramref name="dpi"/>,
    ///     painted with the slide's interpreted shape tree. The surface is first cleared to
    ///     <paramref name="options"/>'s <see cref="PptxRenderOptions.BackgroundColor"/> (opaque
    ///     white by default) - see <see cref="Render(int, int, int, PptxRenderOptions?)"/> for
    ///     details, including how to reproduce a fully transparent background.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     Thrown when <paramref name="slideIndex"/> is negative or greater than or equal to
    ///     <see cref="SlideCount"/>, when <paramref name="dpi"/> is not a positive, finite number,
    ///     or when the computed pixel width/height is non-finite, non-positive, or exceeds
    ///     <see cref="Surface.MaxDimension"/> (validated directly in this method, against
    ///     <paramref name="dpi"/>, before the narrowing cast to <see cref="int"/>).
    /// </exception>
    /// <exception cref="System.IO.InvalidDataException">
    ///     See <see cref="Render(int, int, int, PptxRenderOptions?)"/>.
    /// </exception>
    /// <exception cref="PptxUnsupportedFeatureException">
    ///     See <see cref="Render(int, int, int, PptxRenderOptions?)"/>.
    /// </exception>
    /// <exception cref="ObjectDisposedException">Thrown when this document has been disposed.</exception>
    public Surface Render(int slideIndex, float dpi, PptxRenderOptions? options = null)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!float.IsFinite(dpi) || dpi <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(dpi), dpi, "DPI must be a positive, finite number.");
        }

        // SlideSize is in EMU (914400 EMU/inch); dpi is pixels/inch. SlideSize's own getter
        // re-validates disposal, so no separate ObjectDisposedException check is needed here
        // beyond the one above (kept for a clear, slideIndex-independent failure point before any
        // EMU math runs).
        var slideSize = SlideSize;
        if (slideIndex < 0 || slideIndex >= _slidePartPaths.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(slideIndex), slideIndex, "Slide index is out of range.");
        }

        var scale = dpi / 914400.0;
        var widthPixels = slideSize.WidthEmu * scale;
        var heightPixels = slideSize.HeightEmu * scale;
        if (!double.IsFinite(widthPixels) || !double.IsFinite(heightPixels) ||
            widthPixels <= 0 || heightPixels <= 0 ||
            widthPixels > Surface.MaxDimension || heightPixels > Surface.MaxDimension)
        {
            throw new ArgumentOutOfRangeException(
                nameof(dpi), dpi,
                $"The computed pixel dimensions must be positive and not exceed {Surface.MaxDimension}x{Surface.MaxDimension}.");
        }

        var width = (int)Math.Round(widthPixels, MidpointRounding.AwayFromZero);
        var height = (int)Math.Round(heightPixels, MidpointRounding.AwayFromZero);
        return Render(slideIndex, width, height, options);
    }

    /// <summary>
    ///     Dispatches a single shape-tree node to its own per-kind rendering helper, recursing
    ///     into a group's own children with its composed child transform.
    /// </summary>
    /// <param name="surface">The destination surface to paint onto.</param>
    /// <param name="node">The shape-tree node to dispatch.</param>
    /// <param name="context">
    ///     The owning part's path, layout, master, theme, effective color map, call-local
    ///     picture-tracking list and slide number (see <see cref="NodeRenderContext"/>), threaded
    ///     unchanged through every recursive call.
    /// </param>
    /// <param name="parentToSurface">The accumulated transform from this node's own parent space into surface pixel space.</param>
    /// <param name="skipPlaceholderShapes">
    ///     When <see langword="true"/> (the master/layout decorative-shape walks in
    ///     <see cref="Render(int, int, int, PptxRenderOptions?)"/>), a <see cref="PptxSpShapeNode"/>
    ///     with a non-null <see cref="PptxSpShapeNode.Placeholder"/> is skipped without recursing
    ///     into <see cref="RenderShape"/> - a master/layout's own placeholder shapes are
    ///     edit-mode-only "Click to edit..." prompt content in real PowerPoint and must stay
    ///     invisible when rendering an actual slide; only their non-placeholder siblings (and a
    ///     group's own non-placeholder descendants) are painted. Propagated unchanged into
    ///     recursive calls for a group's own children. Always <see langword="false"/> for the
    ///     slide's own shape-tree walk (a slide's placeholder shapes, unlike a master's/layout's
    ///     own, are real content and must render normally). This same flag also gates
    ///     exception-containment: when <see langword="true"/>, a <see cref="PptxUnsupportedFeatureException"/>
    ///     thrown while painting a single master/layout shape (including one nested inside a
    ///     group) is caught and only that one shape is skipped, so one already-deferred, well-
    ///     formed-but-unsupported decorative shape (for example an EMF picture) cannot abort the
    ///     rest of the slide's rendering. A slide's own shape
    ///     (<see langword="false"/>) is never caught here and continues to hard-fail
    ///     <see cref="Render(int, int, int, PptxRenderOptions?)"/> exactly as before this
    ///     containment was added.
    /// </param>
    /// <param name="depth">
    ///     The number of <see cref="PptxGroupShapeNode"/> levels already entered to reach
    ///     <paramref name="node"/> (<c>0</c> for a slide/layout/master's own top-level shape-tree
    ///     walk, the default for every pre-existing call site). Incremented on the recursive
    ///     <see cref="PptxGroupShapeNode"/> self-call; once it would exceed
    ///     <see cref="MaxGroupShapeNestingDepth"/>, that group's own children are not walked and an
    ///     <see cref="InvalidDataException"/> is thrown instead. Mirrors <see cref="ParseShapeTree"/>'s
    ///     own identical <c>depth</c> parameter/cap - see <see cref="MaxGroupShapeNestingDepth"/>'s
    ///     own remarks for why this bound exists independently at render time: a shape tree is
    ///     parsed once (<see cref="GetLayout"/>/<see cref="GetMaster"/> cache theirs) but may be
    ///     rendered many times, so this walker must not rely solely on the parser's own cap having
    ///     run first.
    /// </param>
    /// <param name="options">
    ///     The render options, consulted for <see cref="PptxRenderOptions.StrictUnsupportedPictures"/>
    ///     and <see cref="PptxRenderOptions.OnUnsupportedPictureSkipped"/> when a picture shape's
    ///     media is an EMF/WMF metafile; <see langword="null"/> means the tolerant defaults.
    /// </param>
    /// <exception cref="InvalidDataException">
    ///     Thrown when a <see cref="PptxGroupShapeNode"/> is nested more than
    ///     <see cref="MaxGroupShapeNestingDepth"/> levels deep.
    /// </exception>
    private void RenderNode(
        Surface surface,
        PptxShapeTreeNode node,
        NodeRenderContext context,
        Matrix3x2 parentToSurface,
        bool skipPlaceholderShapes = false,
        int depth = 0,
        PptxRenderOptions? options = null)
    {
        switch (node)
        {
            case PptxGroupShapeNode group:
                RenderGroupNode(surface, group, context, parentToSurface, skipPlaceholderShapes, depth, options);
                break;

            case PptxSpShapeNode sp:
                RenderSpNode(surface, sp, context, parentToSurface, skipPlaceholderShapes);
                break;

            case PptxPictureShapeNode pic:
                RenderPictureNode(surface, pic, context, parentToSurface, skipPlaceholderShapes, options);
                break;

            case PptxGraphicFrameShapeNode graphicFrame:
                try
                {
                    RenderGraphicFrame(surface, graphicFrame, context.Theme, parentToSurface, context.ColorMap, context.SlideNumber);
                }
                catch (PptxUnsupportedFeatureException) when (skipPlaceholderShapes)
                {
                    // See RenderSpNode's own remarks.
                }

                break;

            case PptxConnectorShapeNode connector:
                try
                {
                    RenderConnector(surface, connector, context.OwnerPartPath, context.Theme, parentToSurface, context.ColorMap, context.RenderImages);
                }
                catch (PptxUnsupportedFeatureException) when (skipPlaceholderShapes)
                {
                    // See RenderSpNode's own remarks. RenderConnector itself
                    // additionally, and unconditionally (regardless of skipPlaceholderShapes),
                    // already narrowly contains the one sub-step realistically able to throw this
                    // same exception type (an exotic/unimplemented connector preset name) to just
                    // that one connector - see RenderConnector's own remarks - so this outer catch
                    // exists only for parity with every other node kind's own containment and is
                    // not expected to ever actually trigger for a connector in practice.
                }

                break;
        }

        // No default arm: PptxShapeTreeNode is a closed hierarchy over exactly these five
        // subtypes (see PptxShapeTree.cs's own remarks) - ParseShapeTree already excludes every
        // other unrecognized element kind before a PptxShapeTreeNode is ever constructed, so
        // there is no sixth case to handle here.
    }

    /// <summary>
    ///     Renders a <see cref="PptxGroupShapeNode"/>'s children with the group's composed child
    ///     transform, enforcing <see cref="MaxGroupShapeNestingDepth"/>.
    /// </summary>
    /// <param name="surface">The destination surface to paint onto.</param>
    /// <param name="group">The group node.</param>
    /// <param name="context">See <see cref="RenderNode"/>.</param>
    /// <param name="parentToSurface">See <see cref="RenderNode"/>.</param>
    /// <param name="skipPlaceholderShapes">See <see cref="RenderNode"/>.</param>
    /// <param name="depth">See <see cref="RenderNode"/>.</param>
    /// <param name="options">See <see cref="RenderNode"/>.</param>
    /// <exception cref="InvalidDataException">Thrown when the group is nested too deeply.</exception>
    private void RenderGroupNode(
        Surface surface,
        PptxGroupShapeNode group,
        NodeRenderContext context,
        Matrix3x2 parentToSurface,
        bool skipPlaceholderShapes,
        int depth,
        PptxRenderOptions? options)
    {
        if (depth >= MaxGroupShapeNestingDepth)
        {
            throw new InvalidDataException(
                $"A group shape is nested beyond the maximum supported depth of {MaxGroupShapeNestingDepth} levels.");
        }

        var childToSurface = group.ChildTransform * parentToSurface;
        foreach (var child in group.Children)
        {
            RenderNode(surface, child, context, childToSurface, skipPlaceholderShapes, depth + 1, options);
        }
    }

    /// <summary>
    ///     Renders a <see cref="PptxSpShapeNode"/> with master/layout graceful-skip containment.
    /// </summary>
    /// <param name="surface">The destination surface to paint onto.</param>
    /// <param name="sp">The shape node.</param>
    /// <param name="context">See <see cref="RenderNode"/>.</param>
    /// <param name="parentToSurface">See <see cref="RenderNode"/>.</param>
    /// <param name="skipPlaceholderShapes">See <see cref="RenderNode"/>.</param>
    private void RenderSpNode(
        Surface surface,
        PptxSpShapeNode sp,
        NodeRenderContext context,
        Matrix3x2 parentToSurface,
        bool skipPlaceholderShapes)
    {
        if (skipPlaceholderShapes && sp.Placeholder is not null)
        {
            return;
        }

        try
        {
            RenderShape(surface, sp, context, parentToSurface);
        }
        catch (PptxUnsupportedFeatureException) when (skipPlaceholderShapes)
        {
            // A master/layout's own decorative shape using an already-deferred, well-
            // formed-but-unsupported feature must not abort the rest of the slide - see
            // pptx-document.md's "Phase 2 Follow-Up: Master/Layout Decorative Shape
            // Rendering" (graceful-skip containment). The `when (skipPlaceholderShapes)`
            // filter means a slide's own shape (skipPlaceholderShapes == false) is never
            // caught here and continues to hard-fail Render exactly as before this fix.
        }
    }

    /// <summary>
    ///     Renders a <see cref="PptxPictureShapeNode"/>, skipping and reporting an unsupported
    ///     EMF/WMF picture in tolerant mode.
    /// </summary>
    /// <param name="surface">The destination surface to paint onto.</param>
    /// <param name="pic">The picture node.</param>
    /// <param name="context">See <see cref="RenderNode"/>.</param>
    /// <param name="parentToSurface">See <see cref="RenderNode"/>.</param>
    /// <param name="skipPlaceholderShapes">See <see cref="RenderNode"/>.</param>
    /// <param name="options">See <see cref="RenderNode"/>.</param>
    private void RenderPictureNode(
        Surface surface,
        PptxPictureShapeNode pic,
        NodeRenderContext context,
        Matrix3x2 parentToSurface,
        bool skipPlaceholderShapes,
        PptxRenderOptions? options)
    {
        try
        {
            // A fallback note is reported only for a slide's own (or group-nested) picture, for
            // the same reason the skipped-metafile report below is: an inherited master/layout
            // picture would otherwise be reported once per slide.
            RenderPicture(
                surface, pic, context.OwnerPartPath, context.Theme, parentToSurface, context.ColorMap, context.RenderImages,
                options?.PreferSvgPictures ?? true,
                skipPlaceholderShapes ? null : options?.OnUnsupportedPictureSkipped,
                context.SvgBudget);
        }
        catch (PptxUnsupportedFeatureException ex) when (
            ex.Feature == MetafileFeatureToken && !skipPlaceholderShapes && !(options?.StrictUnsupportedPictures ?? false))
        {
            // An EMF/WMF vector picture cannot be decoded; skip just this picture (nothing
            // has been painted for it yet - the image is resolved before compositing) and
            // report it, so the rest of the slide still renders. Strict mode filters this
            // clause out and the exception propagates. Only a slide's own (or group-nested)
            // picture is reported: a master/layout picture (skipPlaceholderShapes) falls to
            // the silent clause below in both modes, so the callback is not invoked once
            // per slide for the same inherited picture.
            options?.OnUnsupportedPictureSkipped?.Invoke(ex);
        }
        catch (PptxUnsupportedFeatureException) when (skipPlaceholderShapes)
        {
            // See RenderSpNode's own remarks. Also silently skips a
            // master/layout EMF/WMF picture in both strict and tolerant modes.
        }
    }

    /// <summary>
    ///     Renders a <see cref="PptxSpShapeNode"/> (an ordinary or placeholder shape): resolves
    ///     its geometry/fill/stroke via the Phase 1c pipeline and, when it declares a
    ///     <c>&lt;p:txBody&gt;</c>, its text via the Phase 1d pipeline - substituting any
    ///     <c>&lt;a:fld type="slidenum"&gt;</c> field's cached text with the context's slide number
    ///     immediately after parsing, before layout/measurement (see
    ///     <see cref="SubstituteSlideNumberField"/>).
    /// </summary>
    /// <param name="surface">The destination surface to paint onto.</param>
    /// <param name="node">The shape node to render.</param>
    /// <param name="context">See <see cref="RenderNode"/>.</param>
    /// <param name="parentToSurface">See <see cref="RenderNode"/>.</param>
    private void RenderShape(
        Surface surface,
        PptxSpShapeNode node,
        NodeRenderContext context,
        Matrix3x2 parentToSurface)
    {
        var (ownerPartPath, layout, master, theme, colorMap, renderImages, slideNumber, _) = context;
        Surface ResolveBlipImage(XElement blip) => ResolveAndTrackPictureSurface(ownerPartPath, blip, renderImages);

        XElement? spPrElement;
        XElement? xfrmElement;
        XElement? geometrySpPrElement;
        PptxPlaceholderProperties placeholderProperties;
        string placeholderType;

        if (node.Placeholder is { } placeholder)
        {
            placeholderProperties = ResolvePlaceholderProperties(
                placeholder, layout.Placeholders, master.Placeholders, theme, master.TxStyles);
            spPrElement = placeholderProperties.EffectiveSpPr;
            xfrmElement = placeholderProperties.EffectiveXfrmElement;
            geometrySpPrElement = placeholderProperties.EffectiveGeometrySpPr;
            // Use the resolved effective type (own declared type, else the idx-matched layout
            // placeholder's type, else the schema-defaulted type) rather than the slide
            // placeholder's own raw/schema-defaulted type - see
            // PptxPlaceholderProperties.EffectivePlaceholderType's remarks for why using the raw
            // type here under-resolves an omitted-type title/subtitle placeholder's master
            // text-style bucket to body style.
            placeholderType = placeholderProperties.EffectivePlaceholderType ?? placeholder.Type;
        }
        else
        {
            // A non-placeholder shape has no layout/master ancestor to inherit from, but its own
            // <p:txBody>/<a:lstStyle> still sits between its paragraphs/runs and the master's
            // otherStyle (ECMA-376 21.1.2.4.12) - PowerPoint honors it, so it is the tier-one
            // list style here. Ignoring it dropped e.g. a master's 12pt date/slide-number text
            // box back to the 18pt schema default, wrapping it off the slide bottom.
            var ownListStyle = node.ShapeElement.Element(PresentationNamespace + "txBody")?.Element(DrawingNamespace + "lstStyle");
            placeholderProperties = new PptxPlaceholderProperties(null, ownListStyle, theme, master.TxStyles);
            spPrElement = node.ShapeElement.Element(PresentationNamespace + "spPr");
            xfrmElement = spPrElement?.Element(DrawingNamespace + "xfrm");
            geometrySpPrElement = spPrElement;
            placeholderType = string.Empty;
        }

        if (spPrElement is null || xfrmElement is null || geometrySpPrElement is null)
        {
            // No resolvable <a:xfrm> (or no resolvable <a:prstGeom>/<a:custGeom>) anywhere in
            // this shape's ancestry - skip silently rather than throwing (see this file's Render
            // remarks, Assumption 1 of the companion planning report).
            return;
        }

        var frame = ResolveShapeFrame(xfrmElement);
        var localToSurface = frame.Transform * parentToSurface;

        var geometryPath = ResolveShapeGeometry(geometrySpPrElement, frame.WidthEmu, frame.HeightEmu);
        var transformedPath = geometryPath.Transform(localToSurface);

        // A shape's own "Shape Styles" gallery reference (p:style's fillRef/lnRef) is always read
        // from the slide shape's own element, never inherited from its layout/master placeholder,
        // unlike the fill-position/xfrm/geometry resolution above. This is a documented,
        // narrower-scope limitation - see pptx-document.md's "Phase 2 Follow-Up: Shape Style
        // References" design section.
        var styleElement = node.ShapeElement.Element(PresentationNamespace + "style");

        // An explicit fill-definition child on spPr always wins over a style fillRef
        // (ResolveFill's own "nothing at all" and "explicit noFill" cases are otherwise
        // indistinguishable from its return value alone).
        var fill = HasExplicitFillChild(spPrElement)
            ? ResolveFill(spPrElement, theme, frame.WidthEmu, frame.HeightEmu, colorMap: colorMap, resolveBlipImage: ResolveBlipImage)
            : ResolveShapeStyleFill(styleElement, theme, frame.WidthEmu, frame.HeightEmu, colorMap, ResolveBlipImage);
        FillPaintComposingLocalTransform(surface, transformedPath, fill, localToSurface);

        // An explicit fill-definition child (including <a:noFill/>) on the shape's own <a:ln>
        // wins outright over a style lnRef. A present <a:ln> with no recognized fill-definition
        // child of its own keeps its own width/dash but defers only its color to the style
        // lnRef (falling back to "no stroke" when no style color is available). A fully absent
        // <a:ln> defers entirely to the style lnRef. See ResolveShapeLineStyle's own remarks.
        var lnElement = spPrElement.Element(DrawingNamespace + "ln");
        var lineStyle = ResolveShapeLineStyle(lnElement, styleElement, theme, colorMap, ResolveBlipImage);
        if (lineStyle is not null)
        {
            var strokedOutline = ResolveStrokeOutline(geometryPath, lineStyle, localToSurface).Transform(localToSurface);
            FillPaintComposingLocalTransform(surface, strokedOutline, lineStyle.Paint, localToSurface);
        }

        // A placeholder's own text content is always read from the slide-level shape element
        // itself - only styling inherits from the layout/master, never content (see the
        // companion planning report's Risk 2).
        var txBodyElement = node.ShapeElement.Element(PresentationNamespace + "txBody");
        if (txBodyElement is not null)
        {
            var textBody = ParseTextBody(txBodyElement);
            textBody = SubstituteSlideNumberField(textBody, slideNumber);
            var layoutResult = ResolveTextLayoutForRequest(new TextLayoutRequest
            {
                TextBody = textBody,
                PlaceholderProperties = placeholderProperties,
                Theme = theme,
                PlaceholderType = placeholderType,
                WidthEmu = frame.WidthEmu,
                HeightEmu = frame.HeightEmu,
                FontResolver = ResolveTextFont,
                ColorMap = colorMap,
            });
            PaintTextLayout(surface, layoutResult, localToSurface);
        }
    }

    /// <summary>
    ///     Determines whether <paramref name="fillParentElement"/> declares an explicit
    ///     fill-definition child (<c>&lt;a:noFill&gt;</c>/<c>&lt;a:solidFill&gt;</c>/
    ///     <c>&lt;a:gradFill&gt;</c>/<c>&lt;a:pattFill&gt;</c>/<c>&lt;a:blipFill&gt;</c>) at all -
    ///     needed because <see cref="ResolveFill"/> itself collapses "explicit <c>&lt;a:noFill/&gt;</c>"
    ///     and "no recognized fill-definition child at all" to the same <see cref="PptxNoFill.Instance"/>
    ///     return value, so that return value alone cannot distinguish "this shape explicitly wins
    ///     over its own <c>&lt;p:style&gt;/&lt;a:fillRef&gt;</c>" from "this shape falls back to
    ///     it" (see <see cref="RenderShape"/>).
    /// </summary>
    private static bool HasExplicitFillChild(XElement fillParentElement) =>
        fillParentElement.Element(DrawingNamespace + "noFill") is not null ||
        fillParentElement.Element(DrawingNamespace + "solidFill") is not null ||
        fillParentElement.Element(DrawingNamespace + "gradFill") is not null ||
        fillParentElement.Element(DrawingNamespace + "pattFill") is not null ||
        fillParentElement.Element(DrawingNamespace + "blipFill") is not null;

    /// <summary>
    ///     Resolves a picture surface exactly like <see cref="ResolvePictureSurface"/>, then
    ///     records the decoded <see cref="Surface"/> in <paramref name="renderImages"/> so the
    ///     currently-executing <see cref="Render(int, int, int, PptxRenderOptions?)"/> call
    ///     disposes it once painting completes.
    /// </summary>
    /// <param name="ownerPartPath">See <see cref="ResolvePictureSurface"/>.</param>
    /// <param name="blipFillElement">See <see cref="ResolvePictureSurface"/>.</param>
    /// <param name="renderImages">
    ///     The calling <see cref="Render(int, int, int, PptxRenderOptions?)"/> call's own
    ///     call-local tracking list - threaded explicitly through the render call chain, rather
    ///     than read from a shared instance field, so two concurrent
    ///     <see cref="Render(int, int, int, PptxRenderOptions?)"/> calls on the same
    ///     <see cref="PptxDocument"/> each dispose only the images they themselves decoded.
    /// </param>
    /// <returns>See <see cref="ResolvePictureSurface"/>.</returns>
    private Surface ResolveAndTrackPictureSurface(string ownerPartPath, XElement blipFillElement, List<Surface> renderImages)
    {
        var surface = ResolvePictureSurface(ownerPartPath, blipFillElement);
        renderImages.Add(surface);
        return surface;
    }

    /// <summary>
    ///     Renders a <see cref="PptxPictureShapeNode"/>: decodes and composites its embedded
    ///     image via the Phase 1e picture pipeline, clipped to its own resolved
    ///     <c>&lt;p:spPr&gt;</c>/<c>&lt;a:prstGeom&gt;</c>/<c>&lt;a:custGeom&gt;</c> geometry (see
    ///     <see cref="ResolvePictureClipPath"/>) when it declares a non-<c>rect</c> preset or a
    ///     custom geometry - Phase 2 Follow-Up: Picture Preset-Geometry Clipping - and then, on
    ///     top of the composited image, strokes the picture's own <c>&lt;a:ln&gt;</c> (when
    ///     present) around its resolved geometry (see <see cref="ResolvePictureGeometryPath"/>) -
    ///     Phase 2 Follow-Up: Picture Own-Stroke Outline Rendering. Mirrors <see cref="RenderShape"/>'s
    ///     own fill-then-stroke painting order: the image content paints first, and the stroke
    ///     frames it on top, matching real-world PowerPoint's own visual stacking.
    /// </summary>
    /// <param name="surface">The destination surface to paint onto.</param>
    /// <param name="node">The picture shape-tree node to render.</param>
    /// <param name="ownerPartPath">
    ///     The part path that owns <paramref name="node"/> (the slide's, layout's, or master's own
    ///     part path) - the <c>&lt;a:blip r:embed="..."/&gt;</c> relationship is scoped to this
    ///     part's own <c>.rels</c> file (see <see cref="ResolvePictureSurface"/>).
    /// </param>
    /// <param name="theme">
    ///     The resolved theme, used to resolve the picture's own stroke line style (see
    ///     <see cref="ResolveShapeLineStyle"/>'s <c>theme</c> parameter) - needed because a
    ///     <c>&lt;p:pic&gt;</c>'s own <c>&lt;a:ln&gt;</c> can defer its color to a sibling
    ///     <c>&lt;p:style&gt;/&lt;a:lnRef&gt;</c>, exactly like an ordinary <c>&lt;p:sp&gt;</c>.
    /// </param>
    /// <param name="parentToSurface">The accumulated transform from this node's own parent space into surface pixel space.</param>
    /// <param name="colorMap">
    ///     The effective color map consulted when the resolved stroke paint declares an
    ///     <c>&lt;a:schemeClr val="bg1"/&gt;</c>-shaped token - see <see cref="ResolveShapeLineStyle"/>'s
    ///     matching parameter.
    /// </param>
    /// <param name="renderImages">
    ///     The calling <see cref="Render(int, int, int, PptxRenderOptions?)"/> call's own
    ///     call-local picture-tracking list - see <see cref="ResolveAndTrackPictureSurface"/>.
    /// </param>
    /// <param name="preferSvgPictures">
    ///     Whether an <c>asvg:svgBlip</c> SVG is drawn in preference to the raster fallback
    ///     (<see cref="PptxRenderOptions.PreferSvgPictures"/>).
    /// </param>
    /// <param name="onSvgFallbackNote">
    ///     The callback that receives the note recorded when an SVG picture falls back to its
    ///     raster image, or <see langword="null"/> to record none.
    /// </param>
    /// <param name="svgBudget">The render-wide SVG picture work budget.</param>
    private void RenderPicture(
        Surface surface,
        PptxPictureShapeNode node,
        string ownerPartPath,
        PptxTheme theme,
        Matrix3x2 parentToSurface,
        PptxColorMap colorMap,
        List<Surface> renderImages,
        bool preferSvgPictures,
        Action<PptxUnsupportedFeatureException>? onSvgFallbackNote,
        SvgPictureBudget svgBudget)
    {
        var spPrElement = node.PicElement.Element(PresentationNamespace + "spPr");
        var xfrmElement = spPrElement?.Element(DrawingNamespace + "xfrm");
        if (xfrmElement is null)
        {
            // Schema-malformed (a well-formed <p:pic> always declares this), but tolerated
            // defensively for consistency with the shape/graphic-frame skip policy (see
            // this file's Render remarks).
            return;
        }

        var blipFillElement = node.PicElement.Element(PresentationNamespace + "blipFill");
        if (blipFillElement is null)
        {
            return;
        }

        var frame = ResolveShapeFrame(xfrmElement);
        var localToSurface = frame.Transform * parentToSurface;

        var srcRect = ResolveSrcRect(blipFillElement);
        var image = ResolvePictureImage(
            ownerPartPath, blipFillElement, srcRect, frame, localToSurface, preferSvgPictures, onSvgFallbackNote, renderImages,
            svgBudget, out var transientImage);
        try
        {
            var opacity = ResolvePictureOpacity(blipFillElement);

            // spPrElement is guaranteed non-null here: xfrmElement (checked above) is resolved via
            // spPrElement?.Element(...), so a null xfrmElement would already have returned.
            var clipPath = ResolvePictureClipPath(spPrElement!, frame.WidthEmu, frame.HeightEmu);
            PaintPicture(surface, image, srcRect, localToSurface, frame.WidthEmu, frame.HeightEmu, clipPath, opacity);
        }
        finally
        {
            // A freshly rendered SVG surface is released as soon as it is painted, so a slide
            // with many SVG pictures never holds more than one of them at a time.
            if (transientImage)
            {
                image.Dispose();
            }
        }

        // The picture's own "Shape Styles" gallery reference (p:style's lnRef), mirroring
        // RenderShape's identical sibling-element lookup - a <p:pic> can carry a sibling
        // <p:style> under ECMA-376's CT_Picture schema exactly like a <p:sp>'s CT_Shape.
        var styleElement = node.PicElement.Element(PresentationNamespace + "style");

        // The picture's own <a:ln>: absent entirely until this fix (the root cause this phase
        // resolves - see this method's own remarks and the companion planning report). Resolved
        // via the exact same ResolveShapeLineStyle an ordinary auto-shape already uses - no new
        // line-style-resolution logic needed.
        var lnElement = spPrElement!.Element(DrawingNamespace + "ln");
        var lineStyle = ResolveShapeLineStyle(lnElement, styleElement, theme, colorMap);
        if (lineStyle is not null)
        {
            // Unlike the clip path above (which collapses "no geometry"/"rect" to null - a pure
            // image-content-clip optimization), the stroke outline always needs a concrete
            // geometry path - see ResolvePictureGeometryPath's own remarks for why this is a
            // deliberately separate resolution from clipPath above.
            var geometryPath = ResolvePictureGeometryPath(spPrElement, frame.WidthEmu, frame.HeightEmu);
            var strokedOutline = ResolveStrokeOutline(geometryPath, lineStyle, localToSurface).Transform(localToSurface);
            FillPaintComposingLocalTransform(surface, strokedOutline, lineStyle.Paint, localToSurface);
        }
    }

    /// <summary>
    ///     Renders a <see cref="PptxGraphicFrameShapeNode"/> (a table or, as of Phase 4, a chart):
    ///     paints its already-parsed <see cref="PptxGraphicFrameShapeNode.Table"/> via the
    ///     Phase 1e table pipeline, or its already-parsed <see cref="PptxGraphicFrameShapeNode.Chart"/>
    ///     by rendering it onto its own, dedicated <see cref="Surface"/> (sized via
    ///     <see cref="ResolveGraphicFramePixelSize"/>) with <see cref="ChartRenderer.Render(Chart, int, int, ChartRenderOptions?)"/>
    ///     and compositing that surface onto <paramref name="surface"/> with the exact same
    ///     <see cref="PaintPicture"/> primitive <see cref="RenderPicture"/> already uses for a
    ///     <c>&lt;p:pic&gt;</c> - no new compositing code, only a small pixel-size-derivation
    ///     helper, since a chart (unlike a picture) has no source image of its own whose pixel
    ///     dimensions could be reused directly.
    /// </summary>
    /// <param name="surface">The surface to paint/composite onto.</param>
    /// <param name="node">The parsed graphic-frame node (a table or chart).</param>
    /// <param name="theme">The resolved theme, used to lay out a table's own cell text content.</param>
    /// <param name="parentToSurface">The transform mapping the frame's own parent coordinate space into surface pixel space.</param>
    /// <param name="colorMap">The effective color map consulted while painting a table's own cell text - see <see cref="PaintTable"/>'s matching parameter.</param>
    /// <param name="slideNumber">
    ///     The rendered slide's own 1-based slide number, passed through to <see cref="PaintTable"/>
    ///     so a table cell's own <c>&lt;a:fld type="slidenum"&gt;</c> field resolves the same way a
    ///     non-table shape's does (see <see cref="SubstituteSlideNumberField"/>) - a chart has no
    ///     field text of its own and simply ignores this parameter.
    /// </param>
    private static void RenderGraphicFrame(
        Surface surface, PptxGraphicFrameShapeNode node, PptxTheme theme, Matrix3x2 parentToSurface, PptxColorMap colorMap, int slideNumber)
    {
        // Per ECMA-376's CT_GraphicalObjectFrame, a <p:graphicFrame>'s own position is a direct
        // <p:xfrm> child - not wrapped in a <p:spPr>, unlike an ordinary shape or picture.
        var xfrmElement = node.GraphicFrameElement.Element(PresentationNamespace + "xfrm");
        if (xfrmElement is null)
        {
            return;
        }

        var frame = ResolveShapeFrame(xfrmElement);
        var localToSurface = frame.Transform * parentToSurface;

        if (node.Table is not null)
        {
            PaintTable(surface, node.Table, theme, localToSurface, ResolveTextFont, colorMap, slideNumber);
        }
        else if (node.Chart is not null)
        {
            var (pixelWidth, pixelHeight) = ResolveGraphicFramePixelSize(frame, localToSurface);
            using var chartSurface = ChartRenderer.Render(node.Chart, pixelWidth, pixelHeight);
            PaintPicture(surface, chartSurface, srcRect: null, localToSurface, frame.WidthEmu, frame.HeightEmu);
        }
    }

    /// <summary>
    ///     Derives the pixel dimensions a <c>&lt;p:graphicFrame&gt;</c> chart should be rendered at
    ///     (Phase 4), so <see cref="ChartRenderer.Render(Chart, int, int, ChartRenderOptions?)"/>
    ///     produces a <see cref="Surface"/> whose own pixel size roughly matches the graphic
    ///     frame's own on-slide footprint - mirroring <see cref="PaintPicture"/>'s own corner-
    ///     transform technique for computing a destination bounding box, reused here only to pick
    ///     a render resolution (<see cref="PaintPicture"/> itself is still the method that
    ///     actually composites the rendered chart onto the destination surface).
    /// </summary>
    /// <param name="frame">The graphic frame's own resolved local frame (width/height in EMU).</param>
    /// <param name="localToSurface">The transform mapping the frame's own local space into surface pixel space.</param>
    /// <returns>
    ///     The chart's own render width/height, in pixels, each clamped to
    ///     <c>[1, <see cref="Surface.MaxDimension"/>]</c> so a degenerate (zero/negative) or
    ///     excessively large transformed footprint can never produce an invalid
    ///     <see cref="Surface"/> size.
    /// </returns>
    private static (int Width, int Height) ResolveGraphicFramePixelSize(PptxShapeFrame frame, Matrix3x2 localToSurface)
    {
        var unitToSurface = Matrix3x2.CreateScale(frame.WidthEmu, frame.HeightEmu) * localToSurface;
        var corner00 = Vector2.Transform(new Vector2(0, 0), unitToSurface);
        var corner10 = Vector2.Transform(new Vector2(1, 0), unitToSurface);
        var corner01 = Vector2.Transform(new Vector2(0, 1), unitToSurface);

        var width = (int)MathF.Round(Vector2.Distance(corner00, corner10));
        var height = (int)MathF.Round(Vector2.Distance(corner00, corner01));

        return (
            Math.Clamp(width, 1, Surface.MaxDimension),
            Math.Clamp(height, 1, Surface.MaxDimension));
    }

    /// <summary>
    ///     Renders a <see cref="PptxConnectorShapeNode"/> (Phase 2 Follow-Up: Connector Shape
    ///     Rendering): a <c>&lt;p:cxnSp&gt;</c> straight/elbow/curved connector line, typically
    ///     drawn between two other shapes in a flowchart or diagram, with no text body and
    ///     (unless it explicitly declares one) no fill of its own.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///     Painting order mirrors <see cref="RenderShape"/>'s own fill-then-stroke order: an
    ///     explicit fill (rare for a connector, but valid - see hard requirement #4 of the
    ///     companion planning report) is painted first, then the stroked line outline, then
    ///     either endpoint's own resolved arrowhead.
    ///     </para>
    ///     <para>
    ///     <b>Exception containment.</b> Only <see cref="ResolveShapeGeometry"/> - the one
    ///     realistically able to throw a <see cref="PptxUnsupportedFeatureException"/> for a
    ///     connector (an exotic/unimplemented preset name; see
    ///     <see cref="PptxPresetGeometry.Build"/>) - is wrapped in its own, narrow,
    ///     <em>unconditional</em> try/catch here, deliberately returning (skipping just this one
    ///     connector) regardless of the caller's own <c>skipPlaceholderShapes</c> containment
    ///     policy. This is a deliberate, connector-specific deviation from every other node kind's
    ///     policy (which only ever skips gracefully for a master/layout's own decorative shapes,
    ///     per <see cref="RenderNode"/>'s own remarks): an unsupported connector preset is common
    ///     enough in real-world decks (this phase supports only the straight/bent/curved
    ///     connector families - see <see cref="PptxPresetGeometry"/>) that it should degrade to
    ///     "this one connector is invisible" rather than aborting an entire slide's own rendering,
    ///     even for a slide's own (non-placeholder) shape tree.
    ///     </para>
    /// </remarks>
    private void RenderConnector(
        Surface surface, PptxConnectorShapeNode node, string ownerPartPath, PptxTheme theme, Matrix3x2 parentToSurface,
        PptxColorMap colorMap, List<Surface> renderImages)
    {
        Surface ResolveBlipImage(XElement blip) => ResolveAndTrackPictureSurface(ownerPartPath, blip, renderImages);

        var spPrElement = node.CxnSpElement.Element(PresentationNamespace + "spPr");
        var xfrmElement = spPrElement?.Element(DrawingNamespace + "xfrm");
        if (spPrElement is null || xfrmElement is null)
        {
            // No resolvable <a:xfrm> - skip silently rather than throwing, matching RenderShape's
            // own policy for a shape with no resolvable frame.
            return;
        }

        var frame = ResolveShapeFrame(xfrmElement);
        var localToSurface = frame.Transform * parentToSurface;

        Path geometryPath;
        try
        {
            geometryPath = ResolveShapeGeometry(spPrElement, frame.WidthEmu, frame.HeightEmu);
        }
        catch (PptxUnsupportedFeatureException)
        {
            // See this method's own remarks: an unsupported connector preset degrades to "this
            // one connector is invisible", unconditionally, rather than aborting the slide.
            return;
        }

        if (geometryPath.Subpaths.Count == 0)
        {
            return;
        }

        // A connector has no fill by default (hard requirement #4) - only paint one when the
        // shape's own spPr explicitly declares a recognized fill-definition child, exactly like
        // RenderShape's own "explicit fill-definition child always wins" HasExplicitFillChild
        // check (a connector has no <p:style>/<a:fillRef> style fallback to consult at all).
        if (HasExplicitFillChild(spPrElement))
        {
            var fill = ResolveFill(spPrElement, theme, frame.WidthEmu, frame.HeightEmu, colorMap: colorMap, resolveBlipImage: ResolveBlipImage);
            var transformedPath = geometryPath.Transform(localToSurface);
            FillPaintComposingLocalTransform(surface, transformedPath, fill, localToSurface);
        }

        var styleElement = node.CxnSpElement.Element(PresentationNamespace + "style");
        var lineStyle = ResolveConnectorLineStyle(spPrElement, styleElement, theme, colorMap, ResolveBlipImage);
        if (lineStyle is null)
        {
            return;
        }

        var strokedOutline = ResolveStrokeOutline(geometryPath, lineStyle, localToSurface).Transform(localToSurface);
        FillPaintComposingLocalTransform(surface, strokedOutline, lineStyle.Paint, localToSurface);

        var lnElement = spPrElement.Element(DrawingNamespace + "ln");
        var (startPoint, startTangent, endPoint, endTangent) = ComputeEndpointsAndTangents(geometryPath);

        // headEnd is this connector's own start vertex, oriented pointing backward (away from the
        // line, continuing past the start in the reverse direction of travel) - see
        // PptxDocument.Connectors.cs's own remarks for why this mapping (rather than the other,
        // superficially equally plausible one) matches real PowerPoint-authored connectors.
        var headEnd = ResolveArrowhead(lnElement, "headEnd");
        if (headEnd is not null)
        {
            PaintArrowhead(surface, headEnd, lineStyle, startPoint, -startTangent, localToSurface);
        }

        // tailEnd is this connector's own end vertex, oriented pointing forward (continuing past
        // the end in the same direction of travel).
        var tailEnd = ResolveArrowhead(lnElement, "tailEnd");
        if (tailEnd is not null)
        {
            PaintArrowhead(surface, tailEnd, lineStyle, endPoint, endTangent, localToSurface);
        }
    }

    /// <summary>
    ///     Builds, orients, positions, and paints a single resolved connector arrowhead.
    /// </summary>
    /// <param name="surface">The destination surface to paint onto.</param>
    /// <param name="style">The resolved arrowhead style to paint.</param>
    /// <param name="lineStyle">The connector's own resolved line style (supplies the arrowhead's own size-scale basis and, for an open/stroked arrowhead, its paint/width).</param>
    /// <param name="point">The arrowhead's own tip position, in the connector's local (pre-<paramref name="localToSurface"/>) coordinate space.</param>
    /// <param name="direction">The direction the arrowhead's own tip points toward, in that same local coordinate space - need not be unit length.</param>
    /// <param name="localToSurface">The connector's own resolved local-to-surface transform.</param>
    private static void PaintArrowhead(
        Surface surface, PptxArrowheadStyle style, PptxLineStyle lineStyle, Vector2 point, Vector2 direction, Matrix3x2 localToSurface)
    {
        if (direction == Vector2.Zero)
        {
            direction = Vector2.UnitX;
        }

        var arrowheadPath = PptxArrowheadGeometry.Build(style, lineStyle.WidthEmu);
        if (arrowheadPath.Subpaths.Count == 0)
        {
            return;
        }

        // Rotating/translating in the connector's own local space (before localToSurface is
        // applied) - rather than transforming direction/point into surface space first and
        // rotating there - keeps an arrowhead consistent with any non-uniform scale or flip
        // localToSurface itself carries, exactly like the connector's own stroked line outline
        // (also built and transformed in local space; see RenderConnector).
        var angle = MathF.Atan2(direction.Y, direction.X);
        var orientToSurface = Matrix3x2.CreateRotation(angle) * Matrix3x2.CreateTranslation(point) * localToSurface;
        var transformedArrowhead = arrowheadPath.Transform(orientToSurface);

        if (style.Kind == PptxArrowheadKind.Arrow)
        {
            // The "arrow" open-chevron kind is stroked with the connector's own line paint/width,
            // never dashed (an arrowhead should always read as a solid mark, even on a dashed
            // connector) - built directly from PptxArrowheadGeometry.Build's own open path rather
            // than ResolveStrokeOutline's usual "closed shape outline" path.
            var arrowheadLineStyle = lineStyle with { DashArray = null };
            var strokedArrowhead = ResolveStrokeOutline(arrowheadPath, arrowheadLineStyle, orientToSurface).Transform(orientToSurface);
            FillPaintComposingLocalTransform(surface, strokedArrowhead, lineStyle.Paint, orientToSurface);
        }
        else
        {
            FillPaintComposingLocalTransform(surface, transformedArrowhead, lineStyle.Paint, orientToSurface);
        }
    }
}
