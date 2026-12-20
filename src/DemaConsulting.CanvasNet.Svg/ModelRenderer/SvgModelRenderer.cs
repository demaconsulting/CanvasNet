using System.Numerics;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Drawing;
using DemaConsulting.CanvasNet.Geometry;
using DemaConsulting.CanvasNet.ImageSources;
using DemaConsulting.CanvasNet.Positions;
using DemaConsulting.CanvasNet.Svg.Model;
using static DemaConsulting.CanvasNet.Svg.ModelRenderer.SvgRenderSupport;

namespace DemaConsulting.CanvasNet.Svg.ModelRenderer;

/// <summary>
///     Renders a typed <see cref="SvgDocument"/> onto a <see cref="Surface"/>: the one SVG renderer of the library (issue
///     #184). Every load of <see cref="SvgCodec"/> reads the document into the typed model and draws it here.
/// </summary>
/// <remarks>
///     <para>
///         The renderer follows SVG 2 (SVG 1.1 where SVG 2 is silent), CSS Cascade 4, CSS Values 4, CSS Color 4, CSS Masking 1
///         and Filter Effects 1, and what Chromium and Firefox do; the cases where it departs from the SVG 1.1-era behavior
///         that earlier releases had are listed in the verification document of the Svg package. It builds on the
///         <c>SvgRenderSupport</c> helpers that take plain values (length resolution, the viewport fit, the shape outlines,
///         the stroke outliner, the budgets, the marker placement, the tile and image sampling), and walks model nodes. It covers the
///         root viewport and <c>viewBox</c> fit, <c>g</c>, <c>a</c>, <c>switch</c>, <c>symbol</c>, <c>defs</c>, and
///         <c>use</c>, transforms, <c>display</c>, every basic shape and path data, fill and stroke with colors,
///         <c>currentColor</c>, linear and radial gradients, and <c>pattern</c> paints, dashes, caps, joins, miter limits,
///         opacities, and fill rules, the effects pipeline of <c>clip-path</c>, <c>mask</c>, and <c>filter</c> (with the
///         bounds pre-pass that sizes the offscreen buffers), markers, <c>image</c> (raster data URIs and the host's
///         resolver), text, position bindings, and the hints and reports of <see cref="SvgLoadOptions"/>, <c>visibility</c>
///         and <c>paint-order</c>, and the nested <c>svg</c>, which establishes a viewport of its own.
///     </para>
///     <para>
///         The renderer applies the render budgets (element depth and total elements, the <c>use</c> and <c>marker</c>
///         depths, the geometry work, the cumulative effects work, and the cumulative bounds pre-pass work) and throws
///         <see cref="InvalidDataException"/>. A deferred fault the reader stored on a node is thrown when the walk reaches
///         the node.
///     </para>
///     <para>The class is stateless and thread-safe; every render uses its own context.</para>
/// </remarks>
internal static partial class SvgModelRenderer
{
    /// <summary>Renders a document onto a new surface of the requested size.</summary>
    /// <param name="document">The typed document; must not be null.</param>
    /// <param name="width">The width of the surface in pixels.</param>
    /// <param name="height">The height of the surface in pixels.</param>
    /// <param name="options">The load options, or <see langword="null"/> for the defaults.</param>
    /// <param name="diagnostics">The optional work-counter sink, filled as <see cref="SvgCodec"/> fills it.</param>
    /// <param name="fonts">The optional registry of font faces, as <see cref="SvgCodec.LoadWithFontFaces(Stream, int, int, IReadOnlyDictionary{string, IReadOnlyList{SvgFontFace}}?)"/> takes it.</param>
    /// <returns>A new surface holding the rasterized document.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="document"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the size is not a valid <see cref="Surface"/> size.</exception>
    /// <exception cref="InvalidDataException">
    ///     Thrown when a node holds a deferred fault, the viewport cannot be fitted, or a render budget is exceeded.
    /// </exception>
    public static Surface Render(
        SvgDocument document,
        int width,
        int height,
        SvgLoadOptions? options = null,
        RenderDiagnostics? diagnostics = null,
        IReadOnlyDictionary<string, IReadOnlyList<SvgFontFace>>? fonts = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        var surface = new Surface(width, height);

        // Any exceptional exit must release the surface that was allocated above
        try
        {
            RenderOnto(document, surface, options, diagnostics, fonts);
        }
        catch
        {
            surface.Dispose();
            throw;
        }

        return surface;
    }

    /// <summary>Resolves the viewport, fits it onto the surface, and renders the children of the root.</summary>
    /// <param name="document">The typed document.</param>
    /// <param name="surface">The surface to render onto.</param>
    /// <param name="options">The load options, or <see langword="null"/>.</param>
    /// <param name="diagnostics">The optional work-counter sink.</param>
    /// <param name="fonts">The optional registry of font faces.</param>
    internal static void RenderOnto(
        SvgDocument document,
        Surface surface,
        SvgLoadOptions? options,
        RenderDiagnostics? diagnostics,
        IReadOnlyDictionary<string, IReadOnlyList<SvgFontFace>>? fonts)
    {
        var root = document.Root;

        // A malformed root viewBox is a strict fault: the render throws it before anything else
        if (document.Notes.FaultOf(root) is { } fault)
        {
            throw new InvalidDataException(fault);
        }

        var rootAspect = root.AspectRatio ?? SvgAspectRatio.Default;
        var (origin, size) = ResolveViewBoxOrSize(root);
        var fitTransform = ComputePreserveAspectRatioFit(origin, size, surface.Width, surface.Height, ToCodecAspectRatio(rootAspect));

        // A tiny positive viewBox can overflow the fit scale; it is rejected as a malformed viewport
        if (!IsFiniteTransform(fitTransform))
        {
            throw new InvalidDataException(
                "The SVG document's resolved viewBox/width/height produces a non-finite fit transform.");
        }

        // The transform of the outermost svg (SVG 2) maps its viewport: the viewBox into the viewport (which is the size of the
        // viewBox here, as for the intrinsic size), then the transform, then the viewport onto the surface
        if (root.Transform is { } rootTransform)
        {
            var viewportFit = ComputePreserveAspectRatioFit(origin, size, size.X, size.Y, ToCodecAspectRatio(rootAspect));
            fitTransform = viewportFit * rootTransform * Matrix3x2.CreateScale(surface.Width / size.X, surface.Height / size.Y);
            if (!IsFiniteTransform(fitTransform))
            {
                throw new InvalidDataException("The SVG document's root transform produces a non-finite transform.");
            }
        }

        // The root's own cascade seeds every descendant
        var basis = RenderState.Initial with
        {
            ViewportWidth = size.X,
            ViewportHeight = size.Y,
            RootViewportWidth = size.X,
            RootViewportHeight = size.Y
        };
        var fontEnvironment = new FontEnvironment(fonts, options?.UseSystemFonts ?? true);
        var rootState = ApplyStyle(ModelState.Initial(basis, fontEnvironment), root, isRoot: true);

        // display: none on the root removes the whole document from the rendering (SVG 2, Rendering Model 3.2.3), and so does
        // display: contents, which computes to none for the root element (CSS Display 3, Appendix B): nothing is drawn, no
        // position binding is resolved, and nothing below it is visited
        if (root.Style.Display is { Kind: SvgValueKind.Value, Value: SvgDisplay.None or SvgDisplay.Contents })
        {
            return;
        }

        var context = new Context(document, surface, options, diagnostics);
        var scope = new Scope(0, -1, new GeometryWorkBudget());
        try
        {
            // The bindings are resolved first, so the elements they position are painted at their bound coordinates; the
            // resolution is a dry run of the whole walk, so each bound image is admitted exactly where paint order admits it
            var bindings = HasPositionBindings(document) ? ResolvePositionBindings(rootState, fitTransform, context, options) : null;

            // The root is a container like any other: its opacity, clip-path, mask, and filter apply to its content as one
            // group, in the user space the viewBox makes (the scope starts one level above zero so that its children are at
            // the depth they always were)
            RenderGroupElement(root, root.Children, rootState, fitTransform, context, scope);

            if (bindings is not null)
            {
                ReportPositionBindings(bindings, context);
            }

            context.Hints?.Report();
            context.Unsupported?.Report();
        }
        finally
        {
            // The pictures the dry run resolved are owned by the render
            context.Replay?.Dispose();
        }
    }

    /// <summary>Resolves the root's intrinsic origin and size: the <c>viewBox</c>, then <c>width</c> and <c>height</c>, then 300 by 150.</summary>
    /// <param name="root">The root element.</param>
    /// <returns>The origin and size in user units.</returns>
    internal static (Vector2 Origin, Vector2 Size) ResolveViewBoxOrSize(SvgRoot root)
    {
        if (root.ViewBox is { } viewBox)
        {
            return (new Vector2(viewBox.X, viewBox.Y), new Vector2(viewBox.Width, viewBox.Height));
        }

        // A percentage or viewport unit has no basis yet (the state carries NaN for it), so it counts as absent
        var sizeState = CreateRootSizeState(root);
        var width = ResolveRootLength(root.Width, sizeState);
        var height = ResolveRootLength(root.Height, sizeState);
        if (width is > 0f && height is > 0f)
        {
            return (Vector2.Zero, new Vector2(width.Value, height.Value));
        }

        return (Vector2.Zero, new Vector2(300f, 150f));
    }

    /// <summary>
    ///     Creates the state the root's own <c>width</c> and <c>height</c> resolve against: the root's font size and line
    ///     height with no viewport, the typed counterpart of <c>CreateRootSizeState</c>.
    /// </summary>
    /// <param name="root">The root element.</param>
    /// <returns>
    ///     The state; a font size or line height that depends on the viewport (probed with two viewport sizes) is NaN, so a
    ///     length that needs it counts as absent.
    /// </returns>
    private static RenderState CreateRootSizeState(SvgRoot root)
    {
        var style = root.Style;
        float ReadFontSize(RenderState parent) => ResolveFontSize(null, ValueText(style.FontSize), null, parent);
        LineHeightSpec? ReadLineHeight(RenderState fontState) =>
            ResolveComputedLineHeight(ValueText(style.LineHeight), null, fontState, RenderState.Initial);

        var fontSize = ReadFontSize(WithProbeViewport(RenderState.Initial, SmallProbeViewport));
        if (ProbesDiffer(fontSize, ReadFontSize(WithProbeViewport(RenderState.Initial, LargeProbeViewport))))
        {
            fontSize = float.NaN;
        }

        var fontState = RenderState.Initial with
        {
            FontSize = fontSize,
            RootFontSize = fontSize,
            ViewportWidth = float.NaN,
            ViewportHeight = float.NaN,
            RootViewportWidth = float.NaN,
            RootViewportHeight = float.NaN
        };

        var lineHeight = ReadLineHeight(WithProbeViewport(fontState, SmallProbeViewport));
        var largeLineHeight = ReadLineHeight(WithProbeViewport(fontState, LargeProbeViewport));
        if (lineHeight?.IsMultiplier != largeLineHeight?.IsMultiplier || ProbesDiffer(lineHeight?.Value, largeLineHeight?.Value))
        {
            lineHeight = new LineHeightSpec(float.NaN, IsMultiplier: false);
        }

        return fontState with { LineHeight = lineHeight, RootLineHeight = lineHeight };
    }
    /// <summary>
    ///     Determines whether the root size depends on the root's font size or line height, which a style sheet rule may set:
    ///     no <c>viewBox</c>, and a <c>width</c> or <c>height</c> that resolves differently against two root fonts.
    /// </summary>
    /// <param name="document">The document (only the attributes of its root are read).</param>
    /// <returns><see langword="true"/> when a style sheet could change the size; <see langword="false"/> when a <c>viewBox</c> is present or neither length is font-relative.</returns>
    internal static bool RootSizeDependsOnFont(SvgDocument document)
    {
        var root = document.Root;
        if (root.ViewBox is not null || document.Notes.FaultOf(root) is not null)
        {
            return false;
        }

        // Two root fonts that differ in size and line height: an absolute, percentage or viewport length resolves the
        // same against both (or not at all), a font-relative one does not
        var small = CreateRootFontProbe(10f);
        var large = CreateRootFontProbe(20f);
        return ProbesDiffer(ResolveRootLength(root.Width, small), ResolveRootLength(root.Width, large)) ||
            ProbesDiffer(ResolveRootLength(root.Height, small), ResolveRootLength(root.Height, large));
    }

    /// <summary>Resolves a root <c>width</c> or <c>height</c> leniently: anything unusable counts as absent.</summary>
    /// <param name="length">The specified length, or <see langword="null"/>.</param>
    /// <param name="state">The root-size state.</param>
    /// <returns>The user-unit value, or <see langword="null"/> when absent or not resolvable.</returns>
    private static float? ResolveRootLength(SvgLength? length, RenderState state) =>
        length is { } value && TryResolveSvgLength(value, state, PercentageAxis.Horizontal, out var resolved, out _, enforceMagnitude: false)
            ? resolved
            : null;

    /// <summary>Converts a model <c>preserveAspectRatio</c> to the codec's identical value.</summary>
    /// <param name="ratio">The model value.</param>
    /// <returns>The codec value; the alignment enumerations list the same ten alignments in the same order.</returns>
    private static PreserveAspectRatio ToCodecAspectRatio(SvgAspectRatio ratio) =>
        new((PreserveAspectRatioAlign)(int)ratio.Align, ratio.Slice);

    /// <summary>The recursion depths and the shared geometry budget threaded through the walk.</summary>
    /// <param name="UseDepth">The current <c>use</c> nesting depth.</param>
    /// <param name="ElementDepth">The current element recursion depth.</param>
    /// <param name="WorkBudget">The shared geometry work budget.</param>
    /// <param name="MarkerDepth">The current <c>marker</c> nesting depth; above zero the walk is inside marker content.</param>
    /// <param name="InExcludedContainer">
    ///     Whether the walk is inside content that never reports an arrowhead hint: a <c>symbol</c> met in place, or the
    ///     content of a <c>mask</c> or a <c>pattern</c>.
    /// </param>
    /// <param name="Symbol">
    ///     The viewport of the <c>symbol</c> a <c>use</c> is instantiating, set for exactly the walk of that one node: a
    ///     <c>symbol</c> is never drawn unless a <c>use</c> references it (SVG 2, Structure 5.5), so a symbol met with no
    ///     instance draws nothing.
    /// </param>
    /// <param name="UseViewport">
    ///     The <c>width</c> and <c>height</c> of the <c>use</c> that is instantiating a nested <c>svg</c>, set for exactly the
    ///     walk of that one node: a value other than <c>auto</c> overrides the one of the <c>svg</c> (SVG 2, Structure 5.5).
    /// </param>
    private readonly record struct Scope(int UseDepth, int ElementDepth, GeometryWorkBudget WorkBudget, int MarkerDepth = 0, bool InExcludedContainer = false, SymbolInstance? Symbol = null, UseViewportSize? UseViewport = null)
    {
        /// <summary>Gets this scope one element level deeper.</summary>
        /// <returns>The nested scope.</returns>
        public Scope Nested() => this with { ElementDepth = ElementDepth + 1 };

        /// <summary>Gets this scope one <c>use</c> level and one element level deeper.</summary>
        /// <returns>The nested scope.</returns>
        public Scope NestedUse() => this with { UseDepth = UseDepth + 1, ElementDepth = ElementDepth + 1 };

        /// <summary>Gets this scope one <c>marker</c> level and one element level deeper.</summary>
        /// <returns>The nested scope.</returns>
        public Scope NestedMarker() => this with { MarkerDepth = MarkerDepth + 1, ElementDepth = ElementDepth + 1 };
    }

    /// <summary>The viewport a <c>use</c> of a <c>symbol</c> establishes for the symbol's content.</summary>
    /// <param name="Width">The viewport width, in the user units of the <c>use</c>.</param>
    /// <param name="Height">The viewport height, in the user units of the <c>use</c>.</param>
    /// <param name="Fit">The transform from the symbol's <c>viewBox</c> space into the viewport, or the identity.</param>
    private readonly record struct SymbolInstance(float Width, float Height, Matrix3x2 Fit);

    /// <summary>The per-render data shared by the whole walk.</summary>
    /// <remarks>
    ///     A context targets one surface. The effects pipeline renders content onto offscreen surfaces through
    ///     <see cref="WithSurface"/>, which shares everything else (the counters, the budgets, and the caches), as the
    ///     element renderer shares them through <c>with</c> copies of its context.
    /// </remarks>
    private sealed class Context
    {
        /// <summary>What every context of one render shares.</summary>
        private readonly SharedState _shared;

        /// <summary>Initializes a new instance of the <see cref="Context"/> class.</summary>
        /// <param name="document">The document, for id resolution.</param>
        /// <param name="surface">The pixel target.</param>
        /// <param name="options">The load options, or <see langword="null"/>.</param>
        /// <param name="diagnostics">The optional work-counter sink.</param>
        /// <param name="dryRun">
        ///     Whether this is the dry run of the position bindings: it reports nothing to the host (no hint, no unsupported
        ///     feature, no binding), so only the resolver and the budgets observe it.
        /// </param>
        public Context(SvgDocument document, Surface surface, SvgLoadOptions? options, RenderDiagnostics? diagnostics, bool dryRun = false)
        {
            Document = document;
            Surface = surface;
            _shared = new SharedState(options, diagnostics, dryRun);
        }

        /// <summary>Initializes a new instance of the <see cref="Context"/> class over another surface.</summary>
        /// <param name="other">The context to copy.</param>
        /// <param name="surface">The pixel target.</param>
        private Context(Context other, Surface surface)
        {
            Document = other.Document;
            Surface = surface;
            _shared = other._shared;
        }

        /// <summary>Gets the document.</summary>
        public SvgDocument Document { get; }

        /// <summary>Gets the pixel target.</summary>
        public Surface Surface { get; }

        /// <summary>Gets or sets the number of nodes visited so far, charged against the total-element budget.</summary>
        public int TotalElements
        {
            get => _shared.TotalElements;
            set => _shared.TotalElements = value;
        }

        /// <summary>Gets the arrowhead hint collector, or <see langword="null"/> when no hint handler is set.</summary>
        public ArrowheadHintCollector? Hints => _shared.Hints;

        /// <summary>Gets each gradient's resolved stops, computed once per gradient however often it is referenced.</summary>
        public Dictionary<SvgGradient, IReadOnlyList<GradientStop>> GradientStops => _shared.GradientStops;

        /// <summary>Gets each pattern's content node, resolved once per pattern.</summary>
        public Dictionary<SvgPattern, SvgNode?> PatternContent => _shared.PatternContent;

        /// <summary>Gets each gradient with the attributes it takes from its template chain, resolved once per gradient.</summary>
        public Dictionary<SvgGradient, SvgGradient> GradientAttributes => _shared.GradientAttributes;

        /// <summary>Gets each pattern with the attributes it takes from its template chain, resolved once per pattern.</summary>
        public Dictionary<SvgPattern, SvgPattern> PatternAttributes => _shared.PatternAttributes;

        /// <summary>Gets the painted bounds of each marker's or symbol's content by owner and viewport size, computed once.</summary>
        public Dictionary<(SvgNode Owner, float ViewportWidth, float ViewportHeight), Rect> MarkerContentBounds => _shared.MarkerContentBounds;

        /// <summary>Gets the collector of the features that are not drawn, or <see langword="null"/> when no handler is set.</summary>
        public UnsupportedFeatureCollector? Unsupported => _shared.Unsupported;

        /// <summary>Gets the host's position-binding handler, or <see langword="null"/>.</summary>
        public Action<SvgPositionBinding>? BindingHandler => _shared.BindingHandler;

        /// <summary>Gets or sets the pictures the dry run resolved, replayed by the final walk; <see langword="null"/> without bindings.</summary>
        public ImageReplay? Replay
        {
            get => _shared.Replay;
            set => _shared.Replay = value;
        }

        /// <summary>Gets the selectors the dry run asks each bound image for.</summary>
        public Dictionary<SvgNode, PositionSelection> BoundImages => _shared.BoundImages;

        /// <summary>Gets what the dry run learned about each bound image that paint order admitted.</summary>
        public Dictionary<SvgNode, BoundPicture> BoundPictures => _shared.BoundPictures;

        /// <summary>Gets the images the final walk drew.</summary>
        public HashSet<SvgNode> DrawnImages => _shared.DrawnImages;

        /// <summary>Gets the elements that bindings rewrote, by the node they replace.</summary>
        public Dictionary<SvgNode, SvgNode> Overrides => _shared.Overrides;

        /// <summary>Enumerates the elements that contain a node, nearest first, in the place the node was written.</summary>
        /// <param name="node">The node.</param>
        /// <returns>The ancestors up to the root; none for the root.</returns>
        public IEnumerable<SvgElement> AncestorsOf(SvgNode node) => _shared.AncestorsOf(Document, node);

        /// <summary>Gets the shared effects work budget.</summary>
        public FilterWorkBudget FilterBudget => _shared.FilterBudget;

        /// <summary>Gets the shared cumulative bounds pre-pass budget.</summary>
        public BoundsPrePassWorkBudget BoundsBudget => _shared.BoundsBudget;

        /// <summary>Gets the host's image resolver, or <see langword="null"/> when the host did not opt in.</summary>
        public IImageResolver? ImageResolver => _shared.ImageResolver;

        /// <summary>Creates a context that targets another surface and shares everything else.</summary>
        /// <param name="surface">The pixel target.</param>
        /// <returns>The context.</returns>
        public Context WithSurface(Surface surface) => new(this, surface);
    }

    /// <summary>What every context of one render shares.</summary>
    /// <param name="options">The load options, or <see langword="null"/>.</param>
    /// <param name="diagnostics">The optional work-counter sink.</param>
    /// <param name="dryRun">Whether this is the dry run of the position bindings, which reports nothing to the host.</param>
    private sealed class SharedState(SvgLoadOptions? options, RenderDiagnostics? diagnostics, bool dryRun)
    {
        /// <summary>Gets or sets the number of nodes visited so far.</summary>
        public int TotalElements { get; set; }

        /// <summary>Gets the arrowhead hint collector, or <see langword="null"/>.</summary>
        public ArrowheadHintCollector? Hints { get; } = !dryRun && options?.HintHandler is { } handler ? new ArrowheadHintCollector(handler) : null;

        /// <summary>The parent of each node, built on first use because few documents need it.</summary>
        private Dictionary<SvgNode, SvgNode>? _parents;

        /// <summary>Gets the host's position-binding handler, or <see langword="null"/>.</summary>
        public Action<SvgPositionBinding>? BindingHandler { get; } = dryRun ? null : options?.BindingHandler;

        /// <summary>Gets or sets the pictures the dry run resolved, replayed by the final walk.</summary>
        public ImageReplay? Replay { get; set; }

        /// <summary>Gets the selectors the dry run asks each bound image for, keyed by reference.</summary>
        public Dictionary<SvgNode, PositionSelection> BoundImages { get; } = new(ReferenceEqualityComparer.Instance);

        /// <summary>Gets what the dry run learned about each bound image that paint order admitted, keyed by reference.</summary>
        public Dictionary<SvgNode, BoundPicture> BoundPictures { get; } = new(ReferenceEqualityComparer.Instance);

        /// <summary>Gets the images the final walk drew, by reference.</summary>
        public HashSet<SvgNode> DrawnImages { get; } = new(ReferenceEqualityComparer.Instance);

        /// <summary>Gets the elements that bindings rewrote, keyed by the node they replace.</summary>
        public Dictionary<SvgNode, SvgNode> Overrides { get; } = new(ReferenceEqualityComparer.Instance);

        /// <summary>Gets the collector of the features that are not drawn, or <see langword="null"/>.</summary>
        public UnsupportedFeatureCollector? Unsupported { get; } =
            !dryRun && options?.UnsupportedFeatureHandler is { } handler ? new UnsupportedFeatureCollector(handler) : null;

        /// <summary>Enumerates the elements that contain a node, nearest first.</summary>
        /// <param name="document">The document.</param>
        /// <param name="node">The node.</param>
        /// <returns>The ancestors up to the root.</returns>
        public IEnumerable<SvgElement> AncestorsOf(SvgDocument document, SvgNode node)
        {
            _parents ??= BuildParents(document.Root);
            while (_parents.TryGetValue(node, out var parent))
            {
                if (parent is SvgElement element)
                {
                    yield return element;
                }

                node = parent;
            }
        }

        /// <summary>Maps every node to the node that contains it.</summary>
        /// <param name="root">The root.</param>
        /// <returns>The map, keyed by reference.</returns>
        private static Dictionary<SvgNode, SvgNode> BuildParents(SvgRoot root)
        {
            var parents = new Dictionary<SvgNode, SvgNode>(ReferenceEqualityComparer.Instance);
            var stack = new Stack<SvgNode>();
            stack.Push(root);
            while (stack.Count > 0)
            {
                var parent = stack.Pop();
                foreach (var child in parent.GetChildren())
                {
                    parents.TryAdd(child, parent);
                    stack.Push(child);
                }
            }

            return parents;
        }

        /// <summary>Gets the gradient stop cache, keyed by reference.</summary>
        public Dictionary<SvgGradient, IReadOnlyList<GradientStop>> GradientStops { get; } = new(ReferenceEqualityComparer.Instance);

        /// <summary>Gets the pattern content cache, keyed by reference.</summary>
        public Dictionary<SvgPattern, SvgNode?> PatternContent { get; } = new(ReferenceEqualityComparer.Instance);

        /// <summary>Gets the gradient attribute cache, keyed by reference.</summary>
        public Dictionary<SvgGradient, SvgGradient> GradientAttributes { get; } = new(ReferenceEqualityComparer.Instance);

        /// <summary>Gets the pattern attribute cache, keyed by reference.</summary>
        public Dictionary<SvgPattern, SvgPattern> PatternAttributes { get; } = new(ReferenceEqualityComparer.Instance);

        /// <summary>Gets the marker content bounds cache, keyed by the reference of the marker or symbol and the viewport size.</summary>
        public Dictionary<(SvgNode Owner, float ViewportWidth, float ViewportHeight), Rect> MarkerContentBounds { get; } =
            new(new MarkerBoundsKeyComparer());

        /// <summary>Gets the shared effects work budget.</summary>
        public FilterWorkBudget FilterBudget { get; } = new(diagnostics);

        /// <summary>Gets the shared cumulative bounds pre-pass budget.</summary>
        public BoundsPrePassWorkBudget BoundsBudget { get; } = new();

        /// <summary>Gets the host's image resolver, or <see langword="null"/>.</summary>
        public IImageResolver? ImageResolver { get; } = options?.ImageResolver;
    }

    /// <summary>Compares marker bounds keys by the marker's identity: a model node is a value record that hashes its whole subtree.</summary>
    private sealed class MarkerBoundsKeyComparer : IEqualityComparer<(SvgNode Owner, float ViewportWidth, float ViewportHeight)>
    {
        /// <inheritdoc/>
        public bool Equals((SvgNode Owner, float ViewportWidth, float ViewportHeight) x, (SvgNode Owner, float ViewportWidth, float ViewportHeight) y) =>
            ReferenceEquals(x.Owner, y.Owner) && x.ViewportWidth.CompareTo(y.ViewportWidth) == 0 && x.ViewportHeight.CompareTo(y.ViewportHeight) == 0;

        /// <inheritdoc/>
        public int GetHashCode((SvgNode Owner, float ViewportWidth, float ViewportHeight) key) =>
            HashCode.Combine(System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(key.Owner), key.ViewportWidth, key.ViewportHeight);
    }

    /// <summary>
    ///     Tells whether an element computes to <c>display: none</c>: it says so, or it says <c>contents</c> and is not a
    ///     container that can be stripped from the formatting tree (CSS Display 3, Appendix B: for an SVG shape, text, image,
    ///     or any other element that is not a renderable container, <c>contents</c> computes to <c>none</c>). The property does
    ///     not apply to a <c>symbol</c>, whose instance always computes to <c>inline</c> (SVG 2, Structure 5.9).
    /// </summary>
    /// <param name="element">The element.</param>
    /// <returns><see langword="true"/> when the element and its subtree are not rendered.</returns>
    private static bool ComputesToNone(SvgElement element) =>
        element is not SvgSymbol &&
        element.Style.Display is { Kind: SvgValueKind.Value, Value: var display } &&
        (display == SvgDisplay.None || (display == SvgDisplay.Contents && !IsContainerThatCanBeUnboxed(element)));

    /// <summary>Tells whether an element is one that <c>display: contents</c> strips from the formatting tree.</summary>
    /// <param name="element">The element.</param>
    /// <returns><see langword="true"/> for <c>g</c>, <c>a</c>, <c>switch</c>, and <c>use</c>.</returns>
    private static bool IsContainerThatCanBeUnboxed(SvgElement element) => element is SvgGroup or SvgAnchor or SvgSwitch or SvgUse;

    /// <summary>Tells whether an element is a container that says <c>display: contents</c>, so that its own box is not made.</summary>
    /// <param name="element">The element.</param>
    /// <returns><see langword="true"/> when the element is replaced by its contents.</returns>
    private static bool IsUnboxed(SvgElement element) =>
        IsContainerThatCanBeUnboxed(element) && element.Style.Display is { Kind: SvgValueKind.Value, Value: SvgDisplay.Contents };

    /// <summary>
    ///     Makes the copy of a container that stands for its contents: no transform, no effects (they live in the style), and
    ///     for a <c>use</c> no position or size, which control the layout of the box that is not made.
    /// </summary>
    /// <param name="element">The container that says <c>display: contents</c>.</param>
    /// <returns>The bare element, which only has its children or its reference.</returns>
    private static SvgElement Unbox(SvgElement element) => element switch
    {
        SvgUse use => use with { Style = SvgStyle.Empty, Transform = null, X = default, Y = default, Width = null, Height = null },
        _ => element with { Style = SvgStyle.Empty, Transform = null },
    };

    /// <summary>Tells whether a node only defines content for reference and is never drawn in place.</summary>
    /// <param name="node">The node.</param>
    /// <returns><see langword="true"/> for <c>defs</c>, paint servers, <c>clipPath</c>, <c>mask</c>, <c>marker</c>, and <c>filter</c>.</returns>
    private static bool IsNonRendering(SvgNode node) =>
        node is SvgDefs or SvgPaintServer or SvgClipPath or SvgMask or SvgMarker or SvgFilter;

    /// <summary>
    ///     Tells whether a node is never drawn in place: a definition, or an element the model does not keep (the tombstones of
    ///     a <c>foreignObject</c> and of an unknown element).
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns><see langword="true"/> when the node paints nothing in place.</returns>
    private static bool IsSkipped(SvgNode node) => IsNonRendering(node) || node is not SvgElement;

    /// <summary>Renders one node and, for a container, its children, on top of the inherited state and transform.</summary>
    /// <param name="node">The node.</param>
    /// <param name="parentState">The inherited computed state.</param>
    /// <param name="parentTransform">The accumulated transform of the parent.</param>
    /// <param name="context">The render context.</param>
    /// <param name="scope">The recursion depths and the geometry budget.</param>
    /// <exception cref="InvalidDataException">
    ///     Thrown when the nesting or the total of rendered nodes exceeds its budget, when the node holds a deferred
    ///     fault, or when a descendant fails the same way.
    /// </exception>
    private static void RenderNode(SvgNode node, ModelState parentState, Matrix3x2 parentTransform, Context context, Scope scope)
    {
        // Fail fast before recursing further: an unbounded walk would overflow the stack
        if (scope.ElementDepth >= MaxElementDepth)
        {
            throw new InvalidDataException("SVG element nesting exceeds the supported depth.");
        }

        // The only bound that catches non-cyclic exponential use fan-out is the total of visited nodes
        if (context.TotalElements >= MaxTotalRenderedElements)
        {
            throw new InvalidDataException("SVG document resolves to too many total rendered elements.");
        }

        context.TotalElements++;

        // An element that a position binding rewrote is drawn as rewritten
        if (context.Overrides.Count > 0 && context.Overrides.TryGetValue(node, out var rewritten))
        {
            node = rewritten;
        }

        // Definitions are never drawn in place, and a deferred fault in them is never thrown
        if (IsSkipped(node))
        {
            return;
        }

        var element = (SvgElement)node;

        // display: none removes the element and its whole subtree from the rendering tree (CSS Display 3; SVG 2, Rendering
        // Model); it is not inherited, so only an element's own value counts, and the element a use instantiates is hidden
        // as well because the display property has its normal effect on shadow elements (SVG 2, Rendering Model 3.2.4). A
        // display of none on an ancestor of the referenced element never reaches here, since the walk starts at the target
        // (a sprite sheet inside a hidden svg or defs still renders). The display property does not apply to a symbol, whose
        // instance always computes to inline (SVG 2, Structure 5.9)
        if (ComputesToNone(element))
        {
            return;
        }

        // display: contents on a container strips its own box: its children (or the instance of a use) are drawn in its place,
        // with what they inherit from it but without its transform, position, opacity, clip, mask, or filter (CSS Display 3,
        // Appendix B)
        var unboxed = IsUnboxed(element);
        if (!unboxed && context.Document.Notes.FaultOf(element) is { } fault)
        {
            throw new InvalidDataException(fault);
        }

        var state = ApplyStyle(parentState, element);
        if (unboxed)
        {
            state = state with { Opacity = parentState.Opacity };
            element = Unbox(element);
        }

        var transform = (element.Transform ?? Matrix3x2.Identity) * parentTransform;

        // A composed transform can overflow although every factor is finite; the subtree is then skipped
        if (!IsFiniteTransform(transform))
        {
            ReportSkippedText(element, context, "a non-finite transform");
            return;
        }

        switch (element)
        {
            case SvgGroup group:
                RenderGroupElement(group, group.Children, state, transform, context, scope);
                break;

            case SvgAnchor anchor:
                RenderGroupElement(anchor, anchor.Children, state, transform, context, scope);
                break;

            case SvgSymbol symbol:
                // A symbol is never drawn where it is written, only as the instance a use makes of it (SVG 2, Structure 5.5)
                if (scope.Symbol is { } instance)
                {
                    RenderSymbolInstance(symbol, instance, state, transform, context, scope with { Symbol = null, InExcludedContainer = true });
                }

                break;

            case SvgSwitch switchElement:
                if (SelectSwitchChild(switchElement) is { } chosen)
                {
                    RenderGroupElement(switchElement, [chosen], state, transform, context, scope);
                }
                else
                {
                    ReportSkippedText(switchElement, context, "<switch> without a drawable child");
                }

                break;

            case SvgUse use:
                RenderUse(use, state, transform, context, scope);
                break;

            case SvgNestedSvg nested:
                RenderNestedSvg(nested, state, transform, context, scope);
                break;

            case SvgShape shape:
                RenderShapeNode(shape, state, transform, context, scope);
                break;

            case SvgImage image:
                RenderImage(image, state, transform, context, scope);
                break;

            case SvgText text:
                RenderText(text, state, transform, context, scope);
                break;

            default:
                break;
        }
    }

    /// <summary>
    ///     Renders the children of a <c>g</c>, <c>a</c>, <c>symbol</c>, or <c>switch</c> directly, or as one combined unit
    ///     through the effects pipeline when the element carries its own <c>clip-path</c> or <c>mask</c>.
    /// </summary>
    /// <param name="element">The container, whose own effects apply to all of <paramref name="children"/>.</param>
    /// <param name="children">The children to draw; a <c>switch</c> passes only the child it chose.</param>
    /// <param name="state">The container's computed state.</param>
    /// <param name="transform">The container's composed transform.</param>
    /// <param name="context">The render context.</param>
    /// <param name="scope">The recursion depths and the geometry budget.</param>
    private static void RenderGroupElement(
        SvgElement element,
        IReadOnlyList<SvgNode> children,
        ModelState state,
        Matrix3x2 transform,
        Context context,
        Scope scope)
    {
        // The effects of an element that is part of marker content are never resolved
        var effects = ResolveEffects(element, context, scope.MarkerDepth > 0);
        if (effects.IsEmpty && !NeedsGroupOpacityLayer(state, children, context))
        {
            RenderChildrenDirect(children, state, transform, context, scope.Nested());
            return;
        }

        RenderGroupWithEffects(effects, children, state, transform, context, scope);
    }

    /// <summary>Renders the children of a container one level deeper, directly onto the surface of the context.</summary>
    /// <param name="children">The children to draw.</param>
    /// <param name="state">The container's computed state.</param>
    /// <param name="transform">The transform into the surface of <paramref name="context"/>.</param>
    /// <param name="context">The render context.</param>
    /// <param name="childScope">The scope the children are rendered with, already one level deeper.</param>
    private static void RenderChildrenDirect(IReadOnlyList<SvgNode> children, ModelState state, Matrix3x2 transform, Context context, Scope childScope)
    {
        foreach (var child in children)
        {
            RenderNode(child, state, transform, context, childScope);
        }
    }

    /// <summary>
    ///     Chooses the child a <c>switch</c> draws: the first one that is not a definition, requires no extension, and does
    ///     not require the <c>Extensibility</c> feature (SVG 2, Structure, "The switch element").
    /// </summary>
    /// <param name="switchElement">The <c>switch</c>.</param>
    /// <returns>The chosen child, or <see langword="null"/> when none qualifies.</returns>
    private static SvgNode? SelectSwitchChild(SvgSwitch switchElement)
    {
        foreach (var child in switchElement.Children)
        {
            var conditions = (child as SvgElement)?.Conditions;
            if (IsNonRendering(child) ||
                !string.IsNullOrWhiteSpace(conditions?.RequiredExtensions) ||
                conditions?.RequiredFeatures?.Contains("#Extensibility", StringComparison.Ordinal) == true)
            {
                continue;
            }

            return child;
        }

        return null;
    }

    /// <summary>Renders a <c>use</c> by re-rendering its target in place, offset by its own position.</summary>
    /// <param name="use">The <c>use</c>.</param>
    /// <param name="state">The computed state at the <c>use</c>.</param>
    /// <param name="transform">The composed transform at the <c>use</c>.</param>
    /// <param name="context">The render context.</param>
    /// <param name="scope">The recursion depths and the geometry budget.</param>
    /// <exception cref="InvalidDataException">Thrown when the <c>use</c> nesting is too deep.</exception>
    private static void RenderUse(SvgUse use, ModelState state, Matrix3x2 transform, Context context, Scope scope)
    {
        if (scope.UseDepth >= MaxUseDepth)
        {
            throw new InvalidDataException("Exceeded the maximum <use> reference nesting depth.");
        }

        // A dangling or absent reference draws nothing
        if (use.Href is not { } href || context.Document.Find(href.Id) is not { } target)
        {
            return;
        }

        var offset = new Vector2(
            ResolveStrict(use.X, "x", state.Basis, PercentageAxis.Horizontal),
            ResolveStrict(use.Y, "y", state.Basis, PercentageAxis.Vertical));

        // A symbol target establishes a new viewport at its own x and y, fitted to its own viewBox
        if (!TryResolveUseTarget(use, target, state, out var symbolInstance, out var viewportOrigin, out var targetState))
        {
            return;
        }

        var useTransform = Matrix3x2.CreateTranslation(offset + viewportOrigin) * transform;
        var targetScope = scope.NestedUse() with { Symbol = symbolInstance, UseViewport = UseViewportOf(use, target) };

        // A use that carries its own effects renders its target as one combined unit
        var effects = ResolveEffects(use, context, scope.MarkerDepth > 0);
        if (effects.IsEmpty)
        {
            RenderNode(target, targetState, useTransform, context, targetScope);
            return;
        }

        RenderGroupWithEffects(effects, [target], targetState, useTransform, context, targetScope);
    }

    /// <summary>
    ///     Renders the instance a <c>use</c> makes of a <c>symbol</c>: the symbol's content in the viewport the <c>use</c>
    ///     gives it, clipped to that viewport unless <c>overflow</c> says otherwise (SVG 2, Structure 5.5; the user-agent
    ///     style sheet makes <c>overflow</c> <c>hidden</c> for a <c>symbol</c>).
    /// </summary>
    /// <param name="symbol">The symbol.</param>
    /// <param name="instance">The viewport of the instance.</param>
    /// <param name="state">The symbol's computed state.</param>
    /// <param name="transform">The transform at the viewport's top left corner, before the <c>viewBox</c> fit.</param>
    /// <param name="context">The render context.</param>
    /// <param name="scope">The recursion depths and the budgets; the symbol's own instance is already consumed.</param>
    private static void RenderSymbolInstance(SvgSymbol symbol, SymbolInstance instance, ModelState state, Matrix3x2 transform, Context context, Scope scope)
    {
        var contentTransform = instance.Fit * transform;
        var viewport = new MarkerViewport(instance.Width, instance.Height, instance.Fit, transform);
        var childScope = scope.Nested();
        if (!MarkerClipsToViewport(symbol, context.Document) || SymbolContentFitsViewport(symbol, state, viewport, context, childScope))
        {
            RenderGroupElement(symbol, symbol.Children, state, contentTransform, context, scope);
            return;
        }

        var plan = PlanMarkerClip(context.Surface, viewport, context.FilterBudget);
        switch (plan.Kind)
        {
            case MarkerClipKind.Direct:
                RenderGroupElement(symbol, symbol.Children, state, contentTransform, context, scope);
                return;
            case MarkerClipKind.Nothing:
                return;
        }

        // The content is drawn into a layer that covers the viewport, which is then cut to the viewport and composited
        var content = AllocateMarkerLayer(plan, context.FilterBudget);
        RenderGroupElement(symbol, symbol.Children, state, contentTransform * plan.ToBuffer, context.WithSurface(content), scope);
        FinishClippedMarker(content, plan, viewport, context.Surface, context.FilterBudget);
    }

    /// <summary>
    ///     Tells whether the painted content of a symbol or a nested <c>svg</c> lies inside the viewport of an instance, so that
    ///     clipping would change nothing. The bounds are measured once per owner and viewport size, with the state of the
    ///     first instance.
    /// </summary>
    /// <param name="symbol">The symbol or the nested <c>svg</c>.</param>
    /// <param name="state">The computed state of the content.</param>
    /// <param name="viewport">The instance's viewport.</param>
    /// <param name="context">The render context, which caches the bounds.</param>
    /// <param name="childScope">The scope the content is visited with.</param>
    /// <returns><see langword="true"/> when nothing paints outside the viewport.</returns>
    private static bool SymbolContentFitsViewport(SvgContainer symbol, ModelState state, MarkerViewport viewport, Context context, Scope childScope)
    {
        var key = ((SvgNode)symbol, viewport.Width, viewport.Height);
        if (!context.MarkerContentBounds.TryGetValue(key, out var bounds))
        {
            bounds = ComputeChildrenLocalBounds(symbol.Children, state, context, childScope).Painted;
            context.MarkerContentBounds[key] = bounds;
        }

        return MarkerBoundsFitViewport(bounds, viewport);
    }

    /// <summary>Resolves the nested viewport a <c>use</c> of a <c>symbol</c> establishes.</summary>
    /// <param name="use">The <c>use</c>.</param>
    /// <param name="target">The referenced node; only a <c>symbol</c> is special.</param>
    /// <param name="state">The computed state at the <c>use</c>.</param>
    /// <param name="instance">The viewport of the instance, or <see langword="null"/> for any other target.</param>
    /// <param name="origin">The <c>x</c> and <c>y</c> of the symbol, the viewport's offset from the <c>use</c>'s own offset.</param>
    /// <param name="targetState">The state with the symbol's viewport, or <paramref name="state"/> unchanged.</param>
    /// <returns><see langword="false"/> when the symbol's box is not positive and finite, or its fit overflows.</returns>
    /// <remarks>
    ///     The size of the viewport is the <c>width</c> and <c>height</c> of the <c>use</c> when it has them, otherwise those
    ///     of the symbol, otherwise 100% (SVG 2, Structure 5.5); the position is the <c>x</c> and <c>y</c> of the symbol (SVG
    ///     2) plus those of the <c>use</c>.
    /// </remarks>
    private static bool TryResolveUseTarget(
        SvgUse use,
        SvgNode target,
        ModelState state,
        out SymbolInstance? instance,
        out Vector2 origin,
        out ModelState targetState)
    {
        instance = null;
        origin = Vector2.Zero;
        targetState = state;
        if (target is not SvgSymbol symbol)
        {
            return true;
        }

        // The use's own size wins over the symbol's, and either falls back to the current viewport; a negative size is
        // invalid and ignored (SVG 2, Structure 5.5 and Geometry 7)
        var basis = state.Basis;
        var width = ResolveViewportSize(use.Width, symbol.Width, "width", basis, PercentageAxis.Horizontal, basis.ViewportWidth);
        var height = ResolveViewportSize(use.Height, symbol.Height, "height", basis, PercentageAxis.Vertical, basis.ViewportHeight);
        if (!float.IsFinite(width) || !float.IsFinite(height) || width <= 0f || height <= 0f)
        {
            return false;
        }

        var viewportFit = Matrix3x2.Identity;
        if (symbol.ViewBox is { } viewBox)
        {
            viewportFit = ComputePreserveAspectRatioFit(
                new Vector2(viewBox.X, viewBox.Y),
                new Vector2(viewBox.Width, viewBox.Height),
                width,
                height,
                ToCodecAspectRatio(symbol.AspectRatio));
            if (!IsFiniteTransform(viewportFit))
            {
                return false;
            }
        }

        origin = new Vector2(
            ResolveOptional(symbol.X, "x", basis, PercentageAxis.Horizontal) ?? 0f,
            ResolveOptional(symbol.Y, "y", basis, PercentageAxis.Vertical) ?? 0f);
        if (!float.IsFinite(origin.X) || !float.IsFinite(origin.Y))
        {
            return false;
        }

        instance = new SymbolInstance(width, height, viewportFit);

        // The user coordinate system of the content is the one the viewBox makes, so percentages and viewport units inside
        // resolve against the size of the viewBox when there is one (SVG 2, Coordinate Systems 8.3), else the viewport
        var basisWidth = symbol.ViewBox is { } box ? box.Width : width;
        var basisHeight = symbol.ViewBox is { } box2 ? box2.Height : height;
        targetState = state with { Basis = basis with { ViewportWidth = basisWidth, ViewportHeight = basisHeight } };
        return true;
    }
}
