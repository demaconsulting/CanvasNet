using System.Numerics;
using System.Runtime.ExceptionServices;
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
    /// <param name="SlideIndex">The rendered slide's zero-based index, reported with each skipped element.</param>
    /// <param name="Source">The part (slide, layout, or master) whose shape tree is being walked.</param>
    /// <param name="SurfaceToSlideEmu">
    ///     The transform from surface pixels back to slide EMU, used to express a skipped element's
    ///     frame in slide coordinates.
    /// </param>
    private readonly record struct NodeRenderContext(
        string OwnerPartPath,
        PptxLayout Layout,
        PptxMaster Master,
        PptxTheme Theme,
        PptxColorMap ColorMap,
        List<Surface> RenderImages,
        int SlideNumber,
        SvgPictureBudget SvgBudget,
        int SlideIndex,
        PptxSourcePart Source,
        Matrix3x2 SurfaceToSlideEmu);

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
    ///     Thrown when the slide part, its layout/master/theme relationship chain, or its background
    ///     is malformed - a failure that is not about one element, so it is never contained. Also
    ///     thrown (a resource limit, never contained) when groups are nested too deeply or the
    ///     render-wide SVG picture budget is exhausted by a picture with no raster fallback. When
    ///     <see cref="PptxRenderOptions.StrictUnsupportedElements"/> is set, also thrown for the first
    ///     element whose own DrawingML (<c>&lt;a:xfrm&gt;</c>, <c>&lt;a:prstGeom&gt;</c>/
    ///     <c>&lt;a:custGeom&gt;</c>, <c>&lt;a:solidFill&gt;</c>/<c>&lt;a:gradFill&gt;</c>,
    ///     <c>&lt;p:txBody&gt;</c>, a <c>&lt;p:pic&gt;</c>'s embedded image, or an <c>&lt;a:tbl&gt;</c>)
    ///     is malformed; in the default tolerant mode such an element is skipped and reported instead.
    /// </exception>
    /// <exception cref="PptxUnsupportedFeatureException">
    ///     Thrown, only when <see cref="PptxRenderOptions.StrictUnsupportedElements"/> is set, for the
    ///     first element that declares a well-formed-but-unsupported construct: an unsupported
    ///     <c>&lt;a:prstGeom&gt;</c> preset (including on a <c>&lt;p:pic&gt;</c>'s own clip geometry), a
    ///     radial/path gradient, an unsupported picture condition (a linked, non-embedded image, an
    ///     EMF/WMF metafile, or an unsupported raster image format), or an unsupported graphic frame
    ///     (an OLE object with no preview picture, a SmartArt diagram with no cached drawing, or an
    ///     unsupported chart kind). An OLE object and a SmartArt diagram that carry their fallback (the
    ///     preview picture, the cached drawing) are drawn from it and are not skipped. In the default tolerant mode such an
    ///     element is skipped and reported via <see cref="PptxRenderOptions.OnElementSkipped"/>.
    /// </exception>
    /// <exception cref="ObjectDisposedException">Thrown when this document has been disposed.</exception>
    /// <remarks>
    ///     <para>
    ///         <strong>Element containment.</strong> In the default tolerant mode each shape-tree element
    ///         (and each child of a group) is drawn completely or not at all: everything that can fail
    ///         for the element - its geometry, fill, outline, colors, text layout, and images - is
    ///         resolved before the first pixel is drawn, and only then painted by an action that
    ///         touches the surface. An element that fails with a containable exception (see
    ///         <see cref="IsContainable"/>) is skipped, reported, and the rest of the slide is drawn.
    ///         Cancellation, resource limits, out-of-memory, and programming errors are never contained.
    ///     </para>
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
        var svgBudget = new SvgPictureBudget(options?.SvgPictureBudgetPixels ?? DefaultSvgPictureBudgetPixels, options?.SvgPictureCharged);
        try
        {
            surface.Clear((options ?? PptxRenderOptions.Default).BackgroundColor);

            var slide = GetSlide(slideIndex);
            var layout = GetLayout(slide.LayoutPartPath);
            var master = GetMaster(layout.MasterPartPath);
            var theme = GetTheme(master.ThemePartPath);

            var baseTransform = Matrix3x2.CreateScale(width / (float)SlideSize.WidthEmu, height / (float)SlideSize.HeightEmu);
            var surfaceToSlideEmu = Matrix3x2.Invert(baseTransform, out var inverse) ? inverse : Matrix3x2.Identity;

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
                RenderNode(surface, node, new NodeRenderContext(master.PartPath, layout, master, theme, colorMap, renderImages, slideNumber, svgBudget, slideIndex, PptxSourcePart.Master, surfaceToSlideEmu), baseTransform, skipPlaceholderShapes: true, options: options);
            }

            foreach (var node in layout.ShapeTree)
            {
                RenderNode(surface, node, new NodeRenderContext(layout.PartPath, layout, master, theme, colorMap, renderImages, slideNumber, svgBudget, slideIndex, PptxSourcePart.Layout, surfaceToSlideEmu), baseTransform, skipPlaceholderShapes: true, options: options);
            }

            foreach (var node in slide.ShapeTree)
            {
                RenderNode(surface, node, new NodeRenderContext(slide.PartPath, layout, master, theme, colorMap, renderImages, slideNumber, svgBudget, slideIndex, PptxSourcePart.Slide, surfaceToSlideEmu), baseTransform, options: options);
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
    ///     into <see cref="PrepareShape"/> - a master/layout's own placeholder shapes are
    ///     edit-mode-only "Click to edit..." prompt content in real PowerPoint and must stay
    ///     invisible when rendering an actual slide; only their non-placeholder siblings (and a
    ///     group's own non-placeholder descendants) are painted. Propagated unchanged into
    ///     recursive calls for a group's own children. Always <see langword="false"/> for the
    ///     slide's own shape-tree walk (a slide's placeholder shapes, unlike a master's/layout's
    ///     own, are real content and must render normally).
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
    ///     The render options, consulted for <see cref="PptxRenderOptions.StrictUnsupportedElements"/>
    ///     and <see cref="PptxRenderOptions.OnElementSkipped"/> when an element cannot be drawn;
    ///     <see langword="null"/> means the tolerant defaults.
    /// </param>
    /// <exception cref="InvalidDataException">
    ///     Thrown when a <see cref="PptxGroupShapeNode"/> is nested more than
    ///     <see cref="MaxGroupShapeNestingDepth"/> levels deep (a resource limit), and - in strict
    ///     mode - for the first element that cannot be drawn.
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
        if (node is PptxGroupShapeNode group)
        {
            RenderGroupNode(surface, group, context, parentToSurface, skipPlaceholderShapes, depth, options);
            return;
        }

        if (node is PptxGraphicFrameShapeNode { Diagram: { } diagram } diagramFrame)
        {
            RenderDiagramNode(surface, diagramFrame, diagram, context, parentToSurface, skipPlaceholderShapes, depth, options);
            return;
        }

        if (node is PptxSkippedShapeNode skipped)
        {
            // Failed at parse time (the tree is cached): decide now, per render.
            if (!(skipPlaceholderShapes && IsPlaceholderElement(skipped.Element)))
            {
                if (options?.StrictUnsupportedElements ?? false)
                {
                    ExceptionDispatchInfo.Throw(skipped.Exception);
                }

                ReportSkippedElement(skipped.Element, skipped.Kind, skipped.Exception, context, parentToSurface, options);
            }

            return;
        }

        // Resolve everything that can fail first (touching no pixel), then paint. An element that
        // fails to resolve therefore leaves the surface untouched - see Render's remarks.
        PptxUnsupportedFeatureException? svgFallbackNote = null;
        Action<Surface>? paint;
        try
        {
            paint = PrepareNode(node, context, parentToSurface, skipPlaceholderShapes, options, note => svgFallbackNote = note);
        }
        catch (Exception ex) when (IsContainable(ex) && !(options?.StrictUnsupportedElements ?? false))
        {
            ReportSkippedElement(GetNodeElement(node), GetNodeKind(node), ex, context, parentToSurface, options);
            return;
        }

        // The preparation is done, so painting is next: it also releases a transient SVG surface. The
        // note is reported afterwards, so a callback that throws cannot leave that surface undisposed.
        paint?.Invoke(surface);

        if (svgFallbackNote is not null)
        {
            // The picture was drawn (from its raster fallback); this is a note, not a skip.
            ReportSkippedElement(GetNodeElement(node), GetNodeKind(node), svgFallbackNote, context, parentToSurface, options);
        }
    }

    /// <summary>
    ///     Resolves one non-group, non-skipped node into the action that paints it, touching no
    ///     surface. Everything in a node that can fail (geometry, fill, outline, color, image, text
    ///     layout) is resolved here; the returned action only composites already-resolved values.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="context">See <see cref="RenderNode"/>.</param>
    /// <param name="parentToSurface">See <see cref="RenderNode"/>.</param>
    /// <param name="skipPlaceholderShapes">See <see cref="RenderNode"/>.</param>
    /// <param name="options">See <see cref="RenderNode"/>.</param>
    /// <param name="onSvgFallbackNote">Receives the note recorded when a picture's SVG falls back to its raster image.</param>
    /// <returns>The paint action, or <see langword="null"/> when the node draws nothing.</returns>
    private Action<Surface>? PrepareNode(
        PptxShapeTreeNode node,
        NodeRenderContext context,
        Matrix3x2 parentToSurface,
        bool skipPlaceholderShapes,
        PptxRenderOptions? options,
        Action<PptxUnsupportedFeatureException> onSvgFallbackNote) =>
        node switch
        {
            PptxSpShapeNode sp => skipPlaceholderShapes && sp.Placeholder is not null
                ? null
                : PrepareShape(sp, context, parentToSurface),
            PptxPictureShapeNode pic => PreparePicture(
                pic, context.OwnerPartPath, context.Theme, parentToSurface, context.ColorMap, context.RenderImages,
                options?.PreferSvgPictures ?? true, onSvgFallbackNote, context.SvgBudget),
            PptxGraphicFrameShapeNode graphicFrame => PrepareGraphicFrame(
                graphicFrame, context, parentToSurface, options, onSvgFallbackNote),
            PptxConnectorShapeNode connector => PrepareConnector(
                connector, context.OwnerPartPath, context.Theme, parentToSurface, context.ColorMap, context.RenderImages),

            // No other arm: PptxShapeTreeNode is a closed hierarchy (see PptxShapeTree.cs's own
            // remarks) and groups and skipped nodes were handled by RenderNode.
            _ => throw new InvalidOperationException($"Unexpected shape-tree node '{node.GetType().Name}'."),
        };

    /// <summary>Gets the raw element behind a shape-tree node.</summary>
    /// <param name="node">A node that is neither a group nor a skipped node.</param>
    /// <returns>The node's element.</returns>
    private static XElement GetNodeElement(PptxShapeTreeNode node) =>
        node switch
        {
            PptxSpShapeNode sp => sp.ShapeElement,
            PptxPictureShapeNode pic => pic.PicElement,
            PptxGraphicFrameShapeNode graphicFrame => graphicFrame.GraphicFrameElement,
            PptxConnectorShapeNode connector => connector.CxnSpElement,
            _ => throw new InvalidOperationException($"Unexpected shape-tree node '{node.GetType().Name}'."),
        };

    /// <summary>Gets the element kind of a shape-tree node.</summary>
    /// <param name="node">A node that is neither a group nor a skipped node.</param>
    /// <returns>The node's kind.</returns>
    private static PptxElementKind GetNodeKind(PptxShapeTreeNode node) =>
        node switch
        {
            PptxSpShapeNode => PptxElementKind.Shape,
            PptxPictureShapeNode => PptxElementKind.Picture,
            PptxGraphicFrameShapeNode => PptxElementKind.GraphicFrame,
            PptxConnectorShapeNode => PptxElementKind.Connector,
            _ => throw new InvalidOperationException($"Unexpected shape-tree node '{node.GetType().Name}'."),
        };

    /// <summary>
    ///     Renders a <see cref="PptxGroupShapeNode"/>'s children with the group's composed child
    ///     transform, enforcing <see cref="MaxGroupShapeNestingDepth"/>. Each child is contained on
    ///     its own, so a failing child skips only itself.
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
            throw CreateLimitException(
                $"A group shape is nested beyond the maximum supported depth of {MaxGroupShapeNestingDepth} levels.");
        }

        var childToSurface = group.ChildTransform * parentToSurface;
        foreach (var child in group.Children)
        {
            RenderNode(surface, child, context, childToSurface, skipPlaceholderShapes, depth + 1, options);
        }
    }

    /// <summary>
    ///     Renders the cached drawing of a SmartArt graphic frame: each of its shapes is drawn by
    ///     <see cref="RenderNode"/> (so each is contained on its own, like a group's children), inside the
    ///     frame's transform - the drawing's coordinates are EMU from the frame's own origin - and with the
    ///     drawing part as the owner, since its pictures' relationships belong to that part.
    /// </summary>
    /// <param name="surface">The destination surface to paint onto.</param>
    /// <param name="frameNode">The graphic-frame node.</param>
    /// <param name="diagram">The node's cached drawing.</param>
    /// <param name="context">See <see cref="RenderNode"/>.</param>
    /// <param name="parentToSurface">See <see cref="RenderNode"/>.</param>
    /// <param name="skipPlaceholderShapes">See <see cref="RenderNode"/>.</param>
    /// <param name="depth">See <see cref="RenderNode"/>.</param>
    /// <param name="options">See <see cref="RenderNode"/>.</param>
    /// <exception cref="InvalidDataException">Thrown (a resource limit) when the frame is nested too deeply.</exception>
    private void RenderDiagramNode(
        Surface surface,
        PptxGraphicFrameShapeNode frameNode,
        PptxDiagramDrawing diagram,
        NodeRenderContext context,
        Matrix3x2 parentToSurface,
        bool skipPlaceholderShapes,
        int depth,
        PptxRenderOptions? options)
    {
        if (depth >= MaxGroupShapeNestingDepth)
        {
            throw CreateLimitException(
                $"A SmartArt drawing is nested beyond the maximum supported depth of {MaxGroupShapeNestingDepth} levels.");
        }

        Matrix3x2 childToSurface;
        try
        {
            if (frameNode.GraphicFrameElement.Element(PresentationNamespace + "xfrm") is not { } xfrmElement)
            {
                return;
            }

            childToSurface = diagram.RootTransform * ResolveShapeFrame(xfrmElement).Transform * parentToSurface;
        }
        catch (Exception ex) when (IsContainable(ex) && !(options?.StrictUnsupportedElements ?? false))
        {
            ReportSkippedElement(frameNode.GraphicFrameElement, PptxElementKind.GraphicFrame, ex, context, parentToSurface, options);
            return;
        }

        var childContext = context with { OwnerPartPath = diagram.DrawingPartPath };
        foreach (var child in diagram.Children)
        {
            RenderNode(surface, child, childContext, childToSurface, skipPlaceholderShapes, depth + 1, options);
        }
    }

    /// <summary>
    ///     Resolves a <see cref="PptxSpShapeNode"/> (an ordinary or placeholder shape): resolves
    ///     its geometry/fill/stroke via the Phase 1c pipeline and, when it declares a
    ///     <c>&lt;p:txBody&gt;</c>, its text via the Phase 1d pipeline - substituting any
    ///     <c>&lt;a:fld type="slidenum"&gt;</c> field's cached text with the context's slide number
    ///     immediately after parsing, before layout/measurement (see
    ///     <see cref="SubstituteSlideNumberField"/>) - and returns the action that paints the
    ///     result (fill, then stroke, then text). Nothing is drawn here: every resolver that can
    ///     throw runs before the returned action does, so a shape that cannot be resolved leaves
    ///     the surface untouched.
    /// </summary>
    /// <param name="node">The shape node to render.</param>
    /// <param name="context">See <see cref="RenderNode"/>.</param>
    /// <param name="parentToSurface">See <see cref="RenderNode"/>.</param>
    /// <returns>The paint action, or <see langword="null"/> when the shape has no resolvable frame.</returns>
    private Action<Surface>? PrepareShape(
        PptxSpShapeNode node,
        NodeRenderContext context,
        Matrix3x2 parentToSurface)
    {
        var ownerPartPath = context.OwnerPartPath;
        var layout = context.Layout;
        var master = context.Master;
        var theme = context.Theme;
        var colorMap = context.ColorMap;
        var renderImages = context.RenderImages;
        var slideNumber = context.SlideNumber;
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
            return null;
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

        // An explicit fill-definition child (including <a:noFill/>) on the shape's own <a:ln>
        // wins outright over a style lnRef. A present <a:ln> with no recognized fill-definition
        // child of its own keeps its own width/dash but defers only its color to the style
        // lnRef (falling back to "no stroke" when no style color is available). A fully absent
        // <a:ln> defers entirely to the style lnRef. See ResolveShapeLineStyle's own remarks.
        var lnElement = spPrElement.Element(DrawingNamespace + "ln");
        var lineStyle = ResolveShapeLineStyle(lnElement, styleElement, theme, colorMap, ResolveBlipImage);
        Path? strokedOutline = null;
        if (lineStyle is not null)
        {
            strokedOutline = ResolveStrokeOutline(geometryPath, lineStyle, localToSurface).Transform(localToSurface);
        }

        // A placeholder's own text content is always read from the slide-level shape element
        // itself - only styling inherits from the layout/master, never content (see the
        // companion planning report's Risk 2).
        var txBodyElement = node.ShapeElement.Element(PresentationNamespace + "txBody");
        PptxTextLayout? layoutResult = null;
        if (txBodyElement is not null)
        {
            var textBody = ParseTextBody(txBodyElement);
            textBody = SubstituteSlideNumberField(textBody, slideNumber);
            layoutResult = ResolveTextLayoutForRequest(new TextLayoutRequest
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
        }

        // Everything above can throw; nothing below can for a resolved shape. Painting order is
        // fill, then stroke, then text.
        return surface =>
        {
            FillPaintComposingLocalTransform(surface, transformedPath, fill, localToSurface);
            if (lineStyle is not null && strokedOutline is not null)
            {
                FillPaintComposingLocalTransform(surface, strokedOutline, lineStyle.Paint, localToSurface);
            }

            if (layoutResult is not null)
            {
                PaintTextLayout(surface, layoutResult, localToSurface);
            }
        };
    }

    /// <summary>
    ///     Determines whether <paramref name="fillParentElement"/> declares an explicit
    ///     fill-definition child (<c>&lt;a:noFill&gt;</c>/<c>&lt;a:solidFill&gt;</c>/
    ///     <c>&lt;a:gradFill&gt;</c>/<c>&lt;a:pattFill&gt;</c>/<c>&lt;a:blipFill&gt;</c>) at all -
    ///     needed because <see cref="ResolveFill"/> itself collapses "explicit <c>&lt;a:noFill/&gt;</c>"
    ///     and "no recognized fill-definition child at all" to the same <see cref="PptxNoFill.Instance"/>
    ///     return value, so that return value alone cannot distinguish "this shape explicitly wins
    ///     over its own <c>&lt;p:style&gt;/&lt;a:fillRef&gt;</c>" from "this shape falls back to
    ///     it" (see <see cref="PrepareShape"/>).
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
    ///     Resolves a <see cref="PptxPictureShapeNode"/>: decodes its embedded
    ///     image via the Phase 1e picture pipeline, clipped to its own resolved
    ///     <c>&lt;p:spPr&gt;</c>/<c>&lt;a:prstGeom&gt;</c>/<c>&lt;a:custGeom&gt;</c> geometry (see
    ///     <see cref="ResolvePictureClipPath"/>) when it declares a non-<c>rect</c> preset or a
    ///     custom geometry - Phase 2 Follow-Up: Picture Preset-Geometry Clipping - and then, on
    ///     top of the composited image, strokes the picture's own <c>&lt;a:ln&gt;</c> (when
    ///     present) around its resolved geometry (see <see cref="ResolvePictureGeometryPath"/>) -
    ///     Phase 2 Follow-Up: Picture Own-Stroke Outline Rendering. Mirrors <see cref="PrepareShape"/>'s
    ///     own fill-then-stroke painting order: the image content paints first, and the stroke
    ///     frames it on top, matching real-world PowerPoint's own visual stacking. The image, clip
    ///     geometry, opacity, and outline are all resolved before anything is drawn; the returned
    ///     action composites them and releases a transient SVG surface.
    /// </summary>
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
    /// <returns>The paint action, or <see langword="null"/> when the picture has no resolvable frame or image element.</returns>
    private Action<Surface>? PreparePicture(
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
        if (spPrElement is null || xfrmElement is null)
        {
            // Schema-malformed (a well-formed <p:pic> always declares this), but tolerated
            // defensively for consistency with the shape/graphic-frame skip policy (see
            // this file's Render remarks).
            return null;
        }

        var blipFillElement = node.PicElement.Element(PresentationNamespace + "blipFill") ??
            throw new InvalidDataException("A positioned <p:pic> element has no <p:blipFill> child.");

        var frame = ResolveShapeFrame(xfrmElement);
        var localToSurface = frame.Transform * parentToSurface;

        var srcRect = ResolveSrcRect(blipFillElement);
        var image = ResolvePictureImage(
            ownerPartPath, blipFillElement, srcRect, frame, localToSurface, preferSvgPictures, onSvgFallbackNote, renderImages,
            svgBudget, out var transientImage);

        float opacity;
        Path? clipPath;
        PptxLineStyle? lineStyle;
        Path? strokedOutline = null;
        try
        {
            opacity = ResolvePictureOpacity(blipFillElement);
            clipPath = ResolvePictureClipPath(spPrElement, frame.WidthEmu, frame.HeightEmu);

            // The picture's own "Shape Styles" gallery reference (p:style's lnRef), mirroring
            // PrepareShape's identical sibling-element lookup - a <p:pic> can carry a sibling
            // <p:style> under ECMA-376's CT_Picture schema exactly like a <p:sp>'s CT_Shape.
            var styleElement = node.PicElement.Element(PresentationNamespace + "style");

            // The picture's own <a:ln>, resolved via the exact same ResolveShapeLineStyle an
            // ordinary auto-shape already uses.
            var lnElement = spPrElement.Element(DrawingNamespace + "ln");
            lineStyle = ResolveShapeLineStyle(lnElement, styleElement, theme, colorMap);
            if (lineStyle is not null)
            {
                // Unlike the clip path above (which collapses "no geometry"/"rect" to null - a pure
                // image-content-clip optimization), the stroke outline always needs a concrete
                // geometry path - see ResolvePictureGeometryPath's own remarks for why this is a
                // deliberately separate resolution from clipPath above.
                var geometryPath = ResolvePictureGeometryPath(spPrElement, frame.WidthEmu, frame.HeightEmu);
                strokedOutline = ResolveStrokeOutline(geometryPath, lineStyle, localToSurface).Transform(localToSurface);
            }
        }
        catch
        {
            // The picture is not drawn: release a transient SVG surface now, since the paint
            // action below (which would release it) never runs.
            if (transientImage)
            {
                image.Dispose();
            }

            throw;
        }

        return surface =>
        {
            try
            {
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

            if (lineStyle is not null && strokedOutline is not null)
            {
                FillPaintComposingLocalTransform(surface, strokedOutline, lineStyle.Paint, localToSurface);
            }
        };
    }

    /// <summary>
    ///     Resolves a <see cref="PptxGraphicFrameShapeNode"/> (a table or, as of Phase 4, a chart):
    ///     prepares its already-parsed <see cref="PptxGraphicFrameShapeNode.Table"/> via the
    ///     Phase 1e table pipeline (see <see cref="PrepareTablePaint"/>), or renders its already-parsed
    ///     <see cref="PptxGraphicFrameShapeNode.Chart"/>
    ///     onto its own, dedicated <see cref="Surface"/> (sized via
    ///     <see cref="ResolveGraphicFramePixelSize"/>) with <see cref="ChartRenderer.Render(Chart, int, int, ChartRenderOptions?)"/>
    ///     and composites that surface onto the destination surface with the exact same
    ///     <see cref="PaintPicture"/> primitive <see cref="PreparePicture"/> already uses for a
    ///     <c>&lt;p:pic&gt;</c> - no new compositing code, only a small pixel-size-derivation
    ///     helper, since a chart (unlike a picture) has no source image of its own whose pixel
    ///     dimensions could be reused directly. Nothing is drawn until the returned action runs.
    /// </summary>
    /// <param name="node">The parsed graphic-frame node (a table, chart, or OLE preview picture).</param>
    /// <param name="context">See <see cref="RenderNode"/>.</param>
    /// <param name="parentToSurface">The transform mapping the frame's own parent coordinate space into surface pixel space.</param>
    /// <param name="options">See <see cref="RenderNode"/>.</param>
    /// <param name="onSvgFallbackNote">Receives the note recorded when a preview picture's SVG falls back to its raster image.</param>
    /// <returns>The paint action, or <see langword="null"/> when the frame has no <c>&lt;p:xfrm&gt;</c>.</returns>
    private Action<Surface>? PrepareGraphicFrame(
        PptxGraphicFrameShapeNode node,
        NodeRenderContext context,
        Matrix3x2 parentToSurface,
        PptxRenderOptions? options,
        Action<PptxUnsupportedFeatureException> onSvgFallbackNote)
    {
        // An OLE object is drawn as the preview picture the file carries; the picture was already
        // placed in the frame's own rectangle when the node was parsed.
        if (node.Preview is { } preview)
        {
            return PreparePicture(
                preview, context.OwnerPartPath, context.Theme, parentToSurface, context.ColorMap, context.RenderImages,
                options?.PreferSvgPictures ?? true, onSvgFallbackNote, context.SvgBudget);
        }

        var theme = context.Theme;
        var colorMap = context.ColorMap;
        var slideNumber = context.SlideNumber;

        // Per ECMA-376's CT_GraphicalObjectFrame, a <p:graphicFrame>'s own position is a direct
        // <p:xfrm> child - not wrapped in a <p:spPr>, unlike an ordinary shape or picture.
        var xfrmElement = node.GraphicFrameElement.Element(PresentationNamespace + "xfrm");
        if (xfrmElement is null)
        {
            return null;
        }

        var frame = ResolveShapeFrame(xfrmElement);
        var localToSurface = frame.Transform * parentToSurface;

        if (node.Table is not null)
        {
            return PrepareTablePaint(node.Table, theme, localToSurface, ResolveTextFont, colorMap, slideNumber);
        }

        if (node.Chart is not null)
        {
            var (pixelWidth, pixelHeight) = ResolveGraphicFramePixelSize(frame, localToSurface);
            var chartSurface = ChartRenderer.Render(node.Chart, pixelWidth, pixelHeight);
            return surface =>
            {
                using (chartSurface)
                {
                    PaintPicture(surface, chartSurface, srcRect: null, localToSurface, frame.WidthEmu, frame.HeightEmu);
                }
            };
        }

        return null;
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
    ///     Resolves a <see cref="PptxConnectorShapeNode"/> (Phase 2 Follow-Up: Connector Shape
    ///     Rendering): a <c>&lt;p:cxnSp&gt;</c> straight/elbow/curved connector line, typically
    ///     drawn between two other shapes in a flowchart or diagram, with no text body and
    ///     (unless it explicitly declares one) no fill of its own, and returns the action that
    ///     paints it.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///     Painting order mirrors <see cref="PrepareShape"/>'s own fill-then-stroke order: an
    ///     explicit fill (rare for a connector, but valid - see hard requirement #4 of the
    ///     companion planning report) is painted first, then the stroked line outline, then
    ///     either endpoint's own resolved arrowhead.
    ///     </para>
    ///     <para>
    ///     <b>Exception containment.</b> Like every other element, a connector that cannot be
    ///     resolved (for example an exotic/unimplemented preset name - see
    ///     <see cref="PptxPresetGeometry.Build"/>) throws from here before anything is drawn and is
    ///     contained by <see cref="RenderNode"/>. This replaces the earlier connector-specific,
    ///     unconditional containment of an unsupported preset, which also hid it in strict mode.
    ///     </para>
    /// </remarks>
    private Action<Surface>? PrepareConnector(
        PptxConnectorShapeNode node, string ownerPartPath, PptxTheme theme, Matrix3x2 parentToSurface,
        PptxColorMap colorMap, List<Surface> renderImages)
    {
        Surface ResolveBlipImage(XElement blip) => ResolveAndTrackPictureSurface(ownerPartPath, blip, renderImages);

        var spPrElement = node.CxnSpElement.Element(PresentationNamespace + "spPr");
        var xfrmElement = spPrElement?.Element(DrawingNamespace + "xfrm");
        if (spPrElement is null || xfrmElement is null)
        {
            // No resolvable <a:xfrm> - skip silently rather than throwing, matching PrepareShape's
            // own policy for a shape with no resolvable frame.
            return null;
        }

        var frame = ResolveShapeFrame(xfrmElement);
        var localToSurface = frame.Transform * parentToSurface;

        var geometryPath = ResolveShapeGeometry(spPrElement, frame.WidthEmu, frame.HeightEmu);
        if (geometryPath.Subpaths.Count == 0)
        {
            return null;
        }

        // A connector has no fill by default (hard requirement #4) - only paint one when the
        // shape's own spPr explicitly declares a recognized fill-definition child, exactly like
        // PrepareShape's own "explicit fill-definition child always wins" HasExplicitFillChild
        // check (a connector has no <p:style>/<a:fillRef> style fallback to consult at all).
        Path? fillPath = null;
        PptxPaint? fill = null;
        if (HasExplicitFillChild(spPrElement))
        {
            fill = ResolveFill(spPrElement, theme, frame.WidthEmu, frame.HeightEmu, colorMap: colorMap, resolveBlipImage: ResolveBlipImage);
            fillPath = geometryPath.Transform(localToSurface);
        }

        var styleElement = node.CxnSpElement.Element(PresentationNamespace + "style");
        var lineStyle = ResolveConnectorLineStyle(spPrElement, styleElement, theme, colorMap, ResolveBlipImage);
        if (lineStyle is null)
        {
            return fill is null || fillPath is null
                ? null
                : surface => FillPaintComposingLocalTransform(surface, fillPath, fill, localToSurface);
        }

        var strokedOutline = ResolveStrokeOutline(geometryPath, lineStyle, localToSurface).Transform(localToSurface);

        var lnElement = spPrElement.Element(DrawingNamespace + "ln");
        var (startPoint, startTangent, endPoint, endTangent) = ComputeEndpointsAndTangents(geometryPath);

        // headEnd is this connector's own start vertex, oriented pointing backward (away from the
        // line, continuing past the start in the reverse direction of travel) - see
        // PptxDocument.Connectors.cs's own remarks for why this mapping (rather than the other,
        // superficially equally plausible one) matches real PowerPoint-authored connectors.
        Action<Surface>? headPaint = null;
        var headEnd = ResolveArrowhead(lnElement, "headEnd");
        if (headEnd is not null)
        {
            headPaint = PrepareArrowhead(headEnd, lineStyle, startPoint, -startTangent, localToSurface);
        }

        // tailEnd is this connector's own end vertex, oriented pointing forward (continuing past
        // the end in the same direction of travel).
        Action<Surface>? tailPaint = null;
        var tailEnd = ResolveArrowhead(lnElement, "tailEnd");
        if (tailEnd is not null)
        {
            tailPaint = PrepareArrowhead(tailEnd, lineStyle, endPoint, endTangent, localToSurface);
        }

        return surface =>
        {
            if (fill is not null && fillPath is not null)
            {
                FillPaintComposingLocalTransform(surface, fillPath, fill, localToSurface);
            }

            FillPaintComposingLocalTransform(surface, strokedOutline, lineStyle.Paint, localToSurface);
            headPaint?.Invoke(surface);
            tailPaint?.Invoke(surface);
        };
    }

    /// <summary>
    ///     Builds, orients, and positions a single resolved connector arrowhead, and returns the
    ///     action that paints it.
    /// </summary>
    /// <param name="style">The resolved arrowhead style to paint.</param>
    /// <param name="lineStyle">The connector's own resolved line style (supplies the arrowhead's own size-scale basis and, for an open/stroked arrowhead, its paint/width).</param>
    /// <param name="point">The arrowhead's own tip position, in the connector's local (pre-<paramref name="localToSurface"/>) coordinate space.</param>
    /// <param name="direction">The direction the arrowhead's own tip points toward, in that same local coordinate space - need not be unit length.</param>
    /// <param name="localToSurface">The connector's own resolved local-to-surface transform.</param>
    /// <returns>The paint action, or <see langword="null"/> when the arrowhead has no geometry.</returns>
    private static Action<Surface>? PrepareArrowhead(
        PptxArrowheadStyle style, PptxLineStyle lineStyle, Vector2 point, Vector2 direction, Matrix3x2 localToSurface)
    {
        if (direction == Vector2.Zero)
        {
            direction = Vector2.UnitX;
        }

        var arrowheadPath = PptxArrowheadGeometry.Build(style, lineStyle.WidthEmu);
        if (arrowheadPath.Subpaths.Count == 0)
        {
            return null;
        }

        // Rotating/translating in the connector's own local space (before localToSurface is
        // applied) - rather than transforming direction/point into surface space first and
        // rotating there - keeps an arrowhead consistent with any non-uniform scale or flip
        // localToSurface itself carries, exactly like the connector's own stroked line outline
        // (also built and transformed in local space; see PrepareConnector).
        var angle = MathF.Atan2(direction.Y, direction.X);
        var orientToSurface = Matrix3x2.CreateRotation(angle) * Matrix3x2.CreateTranslation(point) * localToSurface;

        Path paintedPath;
        if (style.Kind == PptxArrowheadKind.Arrow)
        {
            // The "arrow" open-chevron kind is stroked with the connector's own line paint/width,
            // never dashed (an arrowhead should always read as a solid mark, even on a dashed
            // connector) - built directly from PptxArrowheadGeometry.Build's own open path rather
            // than ResolveStrokeOutline's usual "closed shape outline" path.
            var arrowheadLineStyle = lineStyle with { DashArray = null };
            paintedPath = ResolveStrokeOutline(arrowheadPath, arrowheadLineStyle, orientToSurface).Transform(orientToSurface);
        }
        else
        {
            paintedPath = arrowheadPath.Transform(orientToSurface);
        }

        return surface => FillPaintComposingLocalTransform(surface, paintedPath, lineStyle.Paint, orientToSurface);
    }
}
