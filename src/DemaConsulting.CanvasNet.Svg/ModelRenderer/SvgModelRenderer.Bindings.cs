using System.Numerics;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Geometry;
using DemaConsulting.CanvasNet.ImageSources;
using DemaConsulting.CanvasNet.Positions;
using DemaConsulting.CanvasNet.Svg.Model;
using static DemaConsulting.CanvasNet.Svg.ModelRenderer.SvgRenderSupport;

namespace DemaConsulting.CanvasNet.Svg.ModelRenderer;

// The position bindings of the model renderer. A binding writes the position of a labeled point of a linked picture into
// the coordinates of a line, a circle, an ellipse, or a text before the document is painted. The model is immutable, so a
// resolved binding records a rewritten copy of the node that the walk takes in its place. The parsing of a binding value,
// the matching, the mapping into the element's space, the rounding, and the report are helpers of SvgRenderSupport taking
// plain values.
internal static partial class SvgModelRenderer
{
    /// <summary>The layout of one element that is painted in place: its state and its transform into pixel space.</summary>
    /// <param name="State">The cascaded state of the element.</param>
    /// <param name="Transform">The accumulated transform into pixel space.</param>
    private readonly record struct BindingLayout(ModelState State, Matrix3x2 Transform);

    /// <summary>One binding attribute of one element, with what is learned about it while it is resolved.</summary>
    private sealed class BindingWork
    {
        /// <summary>Gets the element that carries the binding.</summary>
        public required SvgNode Element { get; init; }

        /// <summary>Gets the local name of the binding attribute, without a prefix.</summary>
        public required string Name { get; init; }

        /// <summary>Gets the value of the attribute.</summary>
        public required string Value { get; init; }

        /// <summary>Gets the namespace prefix the attribute was written with.</summary>
        public required string Prefix { get; init; }

        /// <summary>Gets the number of elements before the element in document order.</summary>
        public required int Index { get; init; }

        /// <summary>Gets or sets the names of the two attributes the point is written to.</summary>
        public (string X, string Y)? Target { get; set; }

        /// <summary>Gets or sets the id of the named image.</summary>
        public string? ImageId { get; set; }

        /// <summary>Gets or sets the selector of the binding.</summary>
        public PositionSelector? Selector { get; set; }

        /// <summary>Gets or sets the named image once the binding is known to be resolvable.</summary>
        public SvgImage? Image { get; set; }

        /// <summary>Gets or sets the resolved point.</summary>
        public (double X, double Y)? Point { get; set; }

        /// <summary>Gets or sets the failure code.</summary>
        public string? Code { get; set; }

        /// <summary>Gets or sets the failure description.</summary>
        public string? Problem { get; set; }

        /// <summary>Records why the binding could not be resolved.</summary>
        /// <param name="code">The failure code.</param>
        /// <param name="problem">The description.</param>
        public void Fail(string code, string problem)
        {
            Code = code;
            Problem = problem;
        }
    }

    /// <summary>Tells whether any element of the document carries a position binding.</summary>
    /// <param name="document">The document.</param>
    /// <returns><see langword="true"/> when one does.</returns>
    private static bool HasPositionBindings(SvgDocument document) => document.Notes.Nodes.Any(node => document.Notes.BindingOf(node) is not null);

    /// <summary>Enumerates a node and its descendants in document order, without recursion.</summary>
    /// <param name="root">The first node.</param>
    /// <returns>The nodes in document order.</returns>
    private static IEnumerable<SvgNode> DocumentOrder(SvgNode root)
    {
        var stack = new Stack<SvgNode>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            yield return node;
            foreach (var child in node.GetChildren().Reverse())
            {
                stack.Push(child);
            }
        }
    }

    /// <summary>
    ///     Resolves every position binding of the document before it is painted: lays out the elements that are painted in
    ///     place, checks each binding, then dry-runs the whole walk so that each bound image is loaded once, exactly where
    ///     paint order admits it, and matches the selectors against what the dry run loaded.
    /// </summary>
    /// <param name="rootState">The root's cascaded state.</param>
    /// <param name="fitTransform">The transform that fits the viewBox onto the surface.</param>
    /// <param name="context">The render context of the final walk, which receives the rewritten elements and the replay.</param>
    /// <param name="options">The load options, from which the dry run is made.</param>
    /// <returns>The bindings, in document order, to be reported once the final walk is done.</returns>
    /// <remarks>
    ///     <para>
    ///     The budgets (the shared effects work and the resolver's request charge) are charged where paint order reaches an
    ///     image, so the pictures and the effects a document gets do not depend on its bindings. A binding wants the
    ///     position of an image that may come after the elements it positions, so the answer cannot be had during one walk.
    ///     The dry run is a complete walk onto a scratch surface with its own budgets and no report to the host; every
    ///     resolver result it gets is kept (<see cref="ImageReplay"/>), and the final walk, which paints with the rewritten
    ///     elements, takes each result back at the same request instead of asking the host again. Only a document with a
    ///     binding that passed its checks pays for the second walk.
    ///     </para>
    /// </remarks>
    private static List<BindingWork> ResolvePositionBindings(ModelState rootState, Matrix3x2 fitTransform, Context context, SvgLoadOptions? options)
    {
        var layout = BuildBindingLayout(context.Document.Root, rootState, fitTransform);
        var referenced = CollectReferencedNodes(context);

        // Every attribute of the namespace of every element, in document order
        var works = new List<BindingWork>();
        var elementIndex = 0;
        foreach (var node in DocumentOrder(context.Document.Root))
        {
            if (context.Document.Notes.BindingOf(node) is { } binding)
            {
                foreach (var (name, value) in binding.Attributes)
                {
                    var work = new BindingWork { Element = node, Name = name, Value = value, Prefix = "cn", Index = elementIndex };
                    CheckBinding(work, layout, referenced, context);
                    works.Add(work);
                }
            }

            elementIndex++;
        }

        // Each image is asked for once, for all the bindings that name it
        var groups = new List<BoundImage>();
        foreach (var group in works.Where(w => w.Code is null).GroupBy<BindingWork, SvgImage>(w => w.Image!, ReferenceEqualityComparer.Instance))
        {
            if (PrepareImageBindings(group.Key, [.. group], layout[group.Key], context) is { } prepared)
            {
                groups.Add(prepared);
            }
        }

        if (groups.Count > 0)
        {
            ResolveBoundImages(groups, layout, rootState, fitTransform, context, options);
        }

        return works;
    }

    /// <summary>Reports every binding, in document order, to the host's handler.</summary>
    /// <param name="works">The bindings.</param>
    /// <param name="context">The render context of the final walk.</param>
    /// <remarks>
    ///     A binding whose image the final walk did not draw, though the dry run did, is unavailable. That needs the bound
    ///     element's own effects to charge a different amount at its bound coordinates than at the written ones (an
    ///     exhausted budget, and a filter, a mask, or a clip path on the element), so it is rare; the element stays where it
    ///     was painted.
    /// </remarks>
    private static void ReportPositionBindings(List<BindingWork> works, Context context)
    {
        if (context.BindingHandler is not { } handler)
        {
            return;
        }

        foreach (var work in works)
        {
            if (work.Point is not null && !context.DrawnImages.Contains(work.Image!))
            {
                work.Point = null;
                work.Fail(SvgPositionBinding.UnavailableCode, $"the image '{work.ImageId}' was not drawn once the bound elements were painted (the work budget of the render is used up)");
            }

            handler(ToBindingReport(work));
        }
    }

    /// <summary>
    ///     Computes the state and the transform of every element that is painted in place by the same walk as the paint,
    ///     without painting: containers and a chosen <c>switch</c> child are entered, definitions and skipped elements are not.
    /// </summary>
    /// <param name="root">The root.</param>
    /// <param name="rootState">The root's cascaded state.</param>
    /// <param name="fitTransform">The transform that fits the viewBox onto the surface.</param>
    /// <returns>The layout of each painted element, keyed by reference.</returns>
    private static Dictionary<SvgNode, BindingLayout> BuildBindingLayout(SvgRoot root, ModelState rootState, Matrix3x2 fitTransform)
    {
        var layout = new Dictionary<SvgNode, BindingLayout>(ReferenceEqualityComparer.Instance);
        var pending = new Stack<(SvgNode Node, ModelState State, Matrix3x2 Transform, int Depth)>();
        foreach (var child in root.Children.Reverse())
        {
            pending.Push((child, rootState, fitTransform, 0));
        }

        while (pending.Count > 0)
        {
            var (node, parentState, parentTransform, depth) = pending.Pop();
            if (depth >= MaxElementDepth || IsSkipped(node) || node is SvgNestedSvg)
            {
                // A position binding inside a nested svg is reported as not painted directly: the content of a viewport is
                // placed by its own fit, which the binding layout does not follow
                continue;
            }

            var element = (SvgElement)node;
            var state = ApplyStyle(parentState, element);
            if (IsUnboxed(element))
            {
                // A container that says display: contents is replaced by its contents, which keep the transform of its parent
                state = state with { Opacity = parentState.Opacity };
                element = Unbox(element);
            }

            var transform = (element.Transform ?? Matrix3x2.Identity) * parentTransform;
            if (!IsFiniteTransform(transform))
            {
                continue;
            }

            layout[node] = new BindingLayout(state, transform);
            switch (element)
            {
                case SvgGroup or SvgAnchor:
                    foreach (var child in ((SvgContainer)element).Children.Reverse())
                    {
                        pending.Push((child, state, transform, depth + 1));
                    }

                    break;
                case SvgSwitch switchElement when SelectSwitchChild(switchElement) is { } chosen:
                    pending.Push((chosen, state, transform, depth + 1));
                    break;
            }
        }

        return layout;
    }

    /// <summary>Collects the elements that a <c>use</c> or an <c>feImage</c> of the document references by fragment.</summary>
    /// <param name="context">The render context.</param>
    /// <returns>The referenced elements, by reference.</returns>
    private static HashSet<SvgNode> CollectReferencedNodes(Context context)
    {
        var referenced = new HashSet<SvgNode>(ReferenceEqualityComparer.Instance);
        foreach (var node in DocumentOrder(context.Document.Root))
        {
            var href = node switch
            {
                SvgUse use => use.Href is { } reference ? "#" + reference.Id : null,
                SvgFeImage feImage => feImage.Href?.Raw.Trim(),
                _ => null
            };
            if (href is { Length: > 1 } && href[0] == '#' && context.Document.Find(href[1..]) is { } target)
            {
                referenced.Add(target);
            }
        }

        return referenced;
    }

    /// <summary>Checks one binding and records the first reason it cannot be resolved, if any.</summary>
    /// <param name="work">The binding.</param>
    /// <param name="layout">The elements painted in place.</param>
    /// <param name="referenced">The elements that are referenced by fragment.</param>
    /// <param name="context">The render context.</param>
    private static void CheckBinding(BindingWork work, Dictionary<SvgNode, BindingLayout> layout, HashSet<SvgNode> referenced, Context context)
    {
        var elementName = ElementName(work.Element);
        if (!BindingTargets.TryGetValue((elementName, work.Name), out var target))
        {
            work.Fail(SvgPositionBinding.UnsupportedCode, $"the attribute is not a binding of a <{elementName}> (use x1y1 or x2y2 on line, center on circle or ellipse, xy on text)");
            return;
        }

        work.Target = target;
        if (!TryParseBindingValue(work.Value, out var imageId, out var selector, out var problem))
        {
            work.Fail(SvgPositionBinding.MalformedCode, problem!);
            return;
        }

        work.ImageId = imageId;
        work.Selector = selector;

        // The named element must be an image
        var found = context.Document.Find(imageId!);
        if (found is not SvgImage image)
        {
            work.Fail(
                SvgPositionBinding.ImageMissingCode,
                found is null ? $"no element has the id '{imageId}'" : $"the id '{imageId}' names a <{ElementName(found)}>, not an <image>");
            return;
        }

        // Both ends must be painted directly, and exactly once
        if (!layout.ContainsKey(work.Element) || IsReferenced(work.Element, referenced, context))
        {
            work.Fail(SvgPositionBinding.UnsupportedCode, "the element is not painted directly (it is inside defs, a pattern, marker, mask, clip path or nested svg, or referenced by use)");
            return;
        }

        if (!layout.ContainsKey(image) || IsReferenced(image, referenced, context))
        {
            work.Fail(SvgPositionBinding.UnsupportedCode, $"the image '{imageId}' is not painted directly (it is inside defs, a pattern, marker, mask, clip path or nested svg, or referenced by use)");
            return;
        }

        // A text can only take one pair of coordinates
        if (work.Element is SvgText text && (text.Position.X.Count > 1 || text.Position.Y.Count > 1))
        {
            work.Fail(SvgPositionBinding.UnsupportedCode, "the text has a list of x or y coordinates; only a single x and y can be bound");
            return;
        }

        // The image must link an external file, and the resolver must be able to report positions
        var href = image.Href?.Raw.Trim();
        if (string.IsNullOrEmpty(href) || href[0] == '#' || href.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            work.Fail(SvgPositionBinding.UnsupportedCode, $"the image '{imageId}' does not link an external file");
            return;
        }

        if (context.ImageResolver is not IImagePositionResolver)
        {
            work.Fail(SvgPositionBinding.UnsupportedCode, "the image resolver of the render cannot report positions");
            return;
        }

        work.Image = image;
    }

    /// <summary>Tells whether a node, or an element that contains it, is referenced by fragment.</summary>
    /// <param name="node">The node.</param>
    /// <param name="referenced">The referenced elements.</param>
    /// <param name="context">The render context, which knows the ancestors.</param>
    /// <returns><see langword="true"/> when the node or an ancestor is referenced.</returns>
    private static bool IsReferenced(SvgNode node, HashSet<SvgNode> referenced, Context context) =>
        referenced.Contains(node) || context.AncestorsOf(node).Any(referenced.Contains);

    /// <summary>A bound image and the bindings that name it, ready for the dry run.</summary>
    /// <param name="Image">The image.</param>
    /// <param name="Works">The checked bindings that name it, all with a selector within the limit.</param>
    /// <param name="Selection">The union of their selectors, as the resolver is asked for it.</param>
    private sealed record BoundImage(SvgImage Image, List<BindingWork> Works, PositionSelection Selection);

    /// <summary>Where the painter placed a bound image: its box in local units and its accumulated transform.</summary>
    /// <param name="X">The placement x.</param>
    /// <param name="Y">The placement y.</param>
    /// <param name="Width">The placement width.</param>
    /// <param name="Height">The placement height.</param>
    /// <param name="Transform">The accumulated local-to-pixel transform of the image.</param>
    private readonly record struct BoundPlacement(float X, float Y, float Width, float Height, Matrix3x2 Transform);

    /// <summary>What the dry run learned about a bound image that paint order admitted.</summary>
    /// <param name="Resolution">The resolver's answer, or <see langword="null"/> when it gave nothing or the budget declined it.</param>
    /// <param name="Placement">Where the painter placed the image.</param>
    private readonly record struct BoundPicture(ImageResolution? Resolution, BoundPlacement Placement);

    /// <summary>
    ///     The pictures the resolver returned during the dry run, kept so that the final walk takes each back at the same
    ///     request instead of asking the host again; the render owns them and releases them all at its end.
    /// </summary>
    private sealed class ImageReplay : IDisposable
    {
        /// <summary>The recorded results, by image and requested size, in the order the dry run asked.</summary>
        private readonly Dictionary<SvgNode, Dictionary<(int Width, int Height), Queue<Surface?>>> _recorded = new(ReferenceEqualityComparer.Instance);

        /// <summary>The pictures the final walk took (or asked the host for), which it still draws from.</summary>
        private readonly List<Surface> _taken = [];

        /// <summary>Gets or sets a value indicating whether the dry run is over and the results are taken back.</summary>
        public bool Replaying { get; set; }

        /// <summary>Records what the resolver returned for a request of the dry run.</summary>
        /// <param name="image">The image.</param>
        /// <param name="width">The requested width in device pixels.</param>
        /// <param name="height">The requested height in device pixels.</param>
        /// <param name="surface">The picture, or <see langword="null"/> when none is drawn.</param>
        public void Record(SvgNode image, int width, int height, Surface? surface)
        {
            if (!_recorded.TryGetValue(image, out var bySize))
            {
                _recorded[image] = bySize = [];
            }

            if (!bySize.TryGetValue((width, height), out var queue))
            {
                bySize[(width, height)] = queue = new Queue<Surface?>();
            }

            queue.Enqueue(surface);
        }

        /// <summary>Takes back the next result the dry run recorded for a request.</summary>
        /// <param name="image">The image.</param>
        /// <param name="width">The requested width in device pixels.</param>
        /// <param name="height">The requested height in device pixels.</param>
        /// <param name="surface">The picture, or <see langword="null"/> when none is drawn.</param>
        /// <returns><see langword="false"/> when the dry run made no such request, so the host has to be asked.</returns>
        public bool TryTake(SvgNode image, int width, int height, out Surface? surface)
        {
            if (_recorded.TryGetValue(image, out var bySize) && bySize.TryGetValue((width, height), out var queue) && queue.Count > 0)
            {
                surface = queue.Dequeue();
                if (surface is not null)
                {
                    _taken.Add(surface);
                }

                return true;
            }

            surface = null;
            return false;
        }

        /// <summary>Takes ownership of a picture the final walk asked the host for.</summary>
        /// <param name="surface">The picture, or <see langword="null"/>.</param>
        public void Adopt(Surface? surface)
        {
            if (surface is not null)
            {
                _taken.Add(surface);
            }
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            foreach (var surface in _recorded.Values.SelectMany(bySize => bySize.Values).SelectMany(queue => queue))
            {
                surface?.Dispose();
            }

            _recorded.Clear();
            _taken.ForEach(surface => surface.Dispose());
            _taken.Clear();
        }
    }

    /// <summary>
    ///     Prepares the bindings that name one image: numbers the selectors, limits them, and checks that the painter would
    ///     paint the image at all (the plan it makes before it looks at the reference; nothing is charged).
    /// </summary>
    /// <param name="image">The image.</param>
    /// <param name="works">The checked bindings that name it.</param>
    /// <param name="imageLayout">The layout of the image.</param>
    /// <param name="context">The render context.</param>
    /// <returns>The image ready for the dry run, or <see langword="null"/> when none of its bindings can be resolved.</returns>
    private static BoundImage? PrepareImageBindings(SvgImage image, List<BindingWork> works, BindingLayout imageLayout, Context context)
    {
        // The selectors of the image are numbered once; only a bounded number are sent to the resolver
        var texts = works.Select(w => w.Selector!.Text).Distinct(StringComparer.Ordinal).ToList();
        foreach (var work in works.Where(w => texts.IndexOf(w.Selector!.Text) >= PositionSelection.MaxSelectors))
        {
            work.Fail(SvgPositionBinding.UnsupportedCode, $"the image has more than {PositionSelection.MaxSelectors} distinct selectors");
        }

        works = [.. works.Where(w => w.Code is null)];
        var selection = PositionSelection.Parse(texts.Take(PositionSelection.MaxSelectors));

        // The image must be painted at all for its positions to mean anything
        if (PlanImagePaint(image, imageLayout.State, imageLayout.Transform, context, suppressEffects: false) is null)
        {
            works.ForEach(w => w.Fail(
                SvgPositionBinding.UnavailableCode,
                $"the image '{w.ImageId}' is not painted (its size, transform, filter or mask region leaves nothing to draw)"));
            return null;
        }

        return new BoundImage(image, works, selection);
    }

    /// <summary>
    ///     Dry-runs the walk onto a scratch surface, with the bound images asked for their positions where paint order
    ///     reaches them, then matches each binding against what the dry run learned and rewrites the receiving elements.
    /// </summary>
    /// <param name="groups">The bound images.</param>
    /// <param name="layout">The elements painted in place.</param>
    /// <param name="rootState">The root's cascaded state.</param>
    /// <param name="fitTransform">The transform that fits the viewBox onto the surface.</param>
    /// <param name="context">The render context of the final walk.</param>
    /// <param name="options">The load options.</param>
    private static void ResolveBoundImages(
        List<BoundImage> groups,
        Dictionary<SvgNode, BindingLayout> layout,
        ModelState rootState,
        Matrix3x2 fitTransform,
        Context context,
        SvgLoadOptions? options)
    {
        // The dry run has its own counters, budgets, and caches, and reports nothing; only the host's resolver sees it. The
        // replay is owned by the final context from here on, so it is released whichever way the walks end
        var replay = new ImageReplay();
        context.Replay = replay;
        using var scratch = new Surface(context.Surface.Width, context.Surface.Height);
        var dry = new Context(context.Document, scratch, options, null, dryRun: true) { Replay = replay };
        foreach (var group in groups)
        {
            dry.BoundImages[group.Image] = group.Selection;
        }

        var root = context.Document.Root;
        RenderGroupElement(root, root.Children, rootState, fitTransform, dry, new Scope(0, -1, new GeometryWorkBudget()));
        replay.Replaying = true;

        foreach (var group in groups)
        {
            if (!dry.BoundPictures.TryGetValue(group.Image, out var picture))
            {
                group.Works.ForEach(w => w.Fail(
                    SvgPositionBinding.UnavailableCode,
                    $"the image '{w.ImageId}' is not drawn: it is hidden, or the work budget of the render is used up before paint order reaches it"));
            }
            else if (picture.Resolution is not { } resolution)
            {
                group.Works.ForEach(w => w.Fail(SvgPositionBinding.UnavailableCode, "the image was not drawn (see the warnings about the image)"));
            }
            else if (resolution.Positions is not { } positions)
            {
                group.Works.ForEach(w => w.Fail(SvgPositionBinding.UnsupportedCode, $"the source of the image '{w.ImageId}' reports no positions"));
            }
            else
            {
                MatchImageBindings(group, resolution, positions, picture.Placement, layout, context);
            }
        }
    }

    /// <summary>Matches the bindings of one image against its positions.</summary>
    /// <param name="group">The image and its bindings.</param>
    /// <param name="resolution">The resolver's answer.</param>
    /// <param name="positions">The positions of the picture.</param>
    /// <param name="placement">Where the painter placed the image.</param>
    /// <param name="layout">The elements painted in place.</param>
    /// <param name="context">The render context.</param>
    private static void MatchImageBindings(
        BoundImage group,
        ImageResolution resolution,
        IReadOnlyList<ImagePosition> positions,
        BoundPlacement placement,
        Dictionary<SvgNode, BindingLayout> layout,
        Context context)
    {
        // The same transform the painter used for the picture
        var surface = resolution.Surface;
        var fit = ComputePreserveAspectRatioFit(
            Vector2.Zero, new Vector2(surface.Width, surface.Height), placement.Width, placement.Height, ToCodecAspectRatio(group.Image.AspectRatio));
        var imageToDevice = Affine.From(fit) * Affine.From(Matrix3x2.CreateTranslation(placement.X, placement.Y)) * Affine.From(placement.Transform);
        foreach (var work in group.Works)
        {
            MatchBinding(work, positions, resolution.PositionsTruncated, imageToDevice, layout[work.Element].Transform, context);
        }
    }

    /// <summary>
    ///     Asks the host for a picture during the dry run and records the answer; a bound image is asked for its positions
    ///     with the union of the selectors of its bindings, and what the dry run learned about it is kept for the matching.
    /// </summary>
    /// <param name="image">The image.</param>
    /// <param name="href">The trimmed reference.</param>
    /// <param name="placement">Where the painter places the image.</param>
    /// <param name="pixelWidth">The requested width in device pixels.</param>
    /// <param name="pixelHeight">The requested height in device pixels.</param>
    /// <param name="resolver">The host's resolver.</param>
    /// <param name="replay">The record of the dry run.</param>
    /// <param name="context">The context of the dry run.</param>
    /// <returns>The picture, owned by the replay, or <see langword="null"/> when none is drawn.</returns>
    /// <exception cref="InvalidOperationException">Thrown when the resolver throws a <see cref="FormatException"/>.</exception>
    private static Surface? RecordResolvedImage(
        SvgImage image,
        string href,
        BoundPlacement placement,
        int pixelWidth,
        int pixelHeight,
        IImageResolver resolver,
        ImageReplay replay,
        Context context)
    {
        Surface? surface;
        if (context.BoundImages.TryGetValue(image, out var selection) && resolver is IImagePositionResolver positionResolver)
        {
            ImageResolution? resolution;
            try
            {
                resolution = positionResolver.ResolveWithPositions(href, pixelWidth, pixelHeight, selection);
            }
            catch (FormatException ex)
            {
                throw new InvalidOperationException("The SVG image resolver threw a FormatException.", ex);
            }

            surface = ChargeResolvedExcess(resolution?.Surface, pixelWidth, pixelHeight, context.FilterBudget);
            context.BoundPictures.TryAdd(image, new BoundPicture(surface is null ? null : resolution, placement));
        }
        else
        {
            surface = InvokeImageResolver(resolver, context.FilterBudget, href, pixelWidth, pixelHeight);
        }

        replay.Record(image, pixelWidth, pixelHeight, surface);
        return surface;
    }

    /// <summary>
    ///     Takes back the picture the dry run recorded for a request, charging what a picture larger than the request costs
    ///     where paint order reaches the image; a request the dry run did not make is asked of the host.
    /// </summary>
    /// <param name="image">The image.</param>
    /// <param name="href">The trimmed reference.</param>
    /// <param name="pixelWidth">The requested width in device pixels.</param>
    /// <param name="pixelHeight">The requested height in device pixels.</param>
    /// <param name="resolver">The host's resolver.</param>
    /// <param name="replay">The record of the dry run.</param>
    /// <param name="budget">The shared effects budget of the final walk.</param>
    /// <returns>The picture, owned by the replay, or <see langword="null"/> when none is drawn.</returns>
    private static Surface? ReplayResolvedImage(
        SvgImage image,
        string href,
        int pixelWidth,
        int pixelHeight,
        IImageResolver resolver,
        ImageReplay replay,
        FilterWorkBudget budget)
    {
        if (replay.TryTake(image, pixelWidth, pixelHeight, out var recorded))
        {
            return ChargeResolvedExcess(recorded, pixelWidth, pixelHeight, budget, disposeOnDecline: false);
        }

        var surface = InvokeImageResolver(resolver, budget, href, pixelWidth, pixelHeight);
        replay.Adopt(surface);
        return surface;
    }

    /// <summary>Matches one binding against the positions of its picture and, on a match, rewrites the receiving element.</summary>
    /// <param name="work">The binding.</param>
    /// <param name="positions">The positions of the picture, in its pixels.</param>
    /// <param name="truncated">Whether matching positions were cut by the cap.</param>
    /// <param name="imageToDevice">The painter's transform from the picture's pixels to device pixels.</param>
    /// <param name="elementTransform">The receiving element's local-to-device transform.</param>
    /// <param name="context">The render context, which keeps the rewritten element.</param>
    private static void MatchBinding(
        BindingWork work,
        IReadOnlyList<ImagePosition> positions,
        bool truncated,
        Affine imageToDevice,
        Matrix3x2 elementTransform,
        Context context)
    {
        if (MatchBindingPoint(work.Selector!, work.ImageId, positions, truncated, imageToDevice, elementTransform, out var code, out var problem) is not { } point)
        {
            work.Fail(code!, problem!);
            return;
        }

        // Both coordinates are written together, rounded to three decimals, before the element is painted
        var x = Coordinate(point.X);
        var y = Coordinate(point.Y);
        var current = context.Overrides.TryGetValue(work.Element, out var rewritten) ? rewritten : work.Element;
        context.Overrides[work.Element] = current switch
        {
            SvgLine line when work.Name == "x1y1" => line with { X1 = x, Y1 = y },
            SvgLine line => line with { X2 = x, Y2 = y },
            SvgCircle circle => circle with { Cx = x, Cy = y },
            SvgEllipse ellipse => ellipse with { Cx = x, Cy = y },
            SvgText text => text with { Position = text.Position with { X = [x], Y = [y] } },
            _ => current
        };
        work.Point = point;
    }

    /// <summary>Reads a coordinate back from its text of three decimals, so a written-back document reads the same number.</summary>
    /// <param name="value">The rounded coordinate.</param>
    /// <returns>The length in user units.</returns>
    private static SvgLength Coordinate(double value) =>
        new(float.Parse(FormatCoordinate(value), System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>Builds the report of a binding.</summary>
    /// <param name="work">The binding.</param>
    /// <returns>The report.</returns>
    private static SvgPositionBinding ToBindingReport(BindingWork work) =>
        BuildBindingReport(
            ElementName(work.Element),
            work.Element.Id,
            work.Prefix,
            work.Index,
            work.Name,
            work.Value,
            work.ImageId,
            work.Selector?.Text,
            work.Target,
            work.Point,
            work.Code,
            work.Problem);
}
