using System.Numerics;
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
    private static bool HasPositionBindings(SvgDocument document) => DocumentOrder(document.Root).Any(node => node.Extras?.Binding is not null);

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
    ///     place, checks each binding, loads each bound image once, matches the selectors, and reports every binding.
    /// </summary>
    /// <param name="rootState">The root's cascaded state.</param>
    /// <param name="fitTransform">The transform that fits the viewBox onto the surface.</param>
    /// <param name="context">The render context.</param>
    private static void ResolvePositionBindings(ModelState rootState, Matrix3x2 fitTransform, Context context)
    {
        var layout = BuildBindingLayout(context.Document.Root, rootState, fitTransform);
        var referenced = CollectReferencedNodes(context);

        // Every attribute of the namespace of every element, in document order
        var works = new List<BindingWork>();
        var fallbackIndex = 0;
        foreach (var node in DocumentOrder(context.Document.Root))
        {
            if (node.Extras?.Binding is { } binding)
            {
                var prefix = binding.Source?.Prefix ?? "cn";
                var index = binding.Source?.ElementIndex ?? fallbackIndex;
                foreach (var (name, value) in binding.Source?.Attributes ?? CanonicalAttributes(binding))
                {
                    var work = new BindingWork { Element = node, Name = name, Value = value, Prefix = prefix, Index = index };
                    CheckBinding(work, layout, referenced, context);
                    works.Add(work);
                }
            }

            fallbackIndex++;
        }

        // Each image is loaded once, for all the bindings that name it
        foreach (var group in works.Where(w => w.Code is null).GroupBy<BindingWork, SvgImage>(w => w.Image!, ReferenceEqualityComparer.Instance))
        {
            ResolveImageBindings(group.Key, [.. group], layout[group.Key], layout, context);
        }

        if (context.BindingHandler is { } handler)
        {
            foreach (var work in works)
            {
                handler(ToBindingReport(work));
            }
        }
    }

    /// <summary>Lists the binding attributes of a node that was built without a source.</summary>
    /// <param name="binding">The bindings.</param>
    /// <returns>The specified attributes in the canonical order.</returns>
    private static IEnumerable<(string Name, string Value)> CanonicalAttributes(SvgPositionBindings binding)
    {
        if (binding.X1Y1 is { } x1y1)
        {
            yield return ("x1y1", x1y1);
        }

        if (binding.X2Y2 is { } x2y2)
        {
            yield return ("x2y2", x2y2);
        }

        if (binding.Center is { } center)
        {
            yield return ("center", center);
        }

        if (binding.Xy is { } xy)
        {
            yield return ("xy", xy);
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

    /// <summary>Resolves the bindings that name one image: loads it once, then matches each selector.</summary>
    /// <param name="image">The image.</param>
    /// <param name="works">The checked bindings that name it.</param>
    /// <param name="imageLayout">The layout of the image.</param>
    /// <param name="layout">The elements painted in place.</param>
    /// <param name="context">The render context.</param>
    private static void ResolveImageBindings(
        SvgImage image,
        List<BindingWork> works,
        BindingLayout imageLayout,
        Dictionary<SvgNode, BindingLayout> layout,
        Context context)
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
        if (PlanImagePaint(image, imageLayout.State, imageLayout.Transform, context, suppressEffects: false) is not { } plan)
        {
            works.ForEach(w => w.Fail(
                SvgPositionBinding.UnavailableCode,
                $"the image '{w.ImageId}' is not painted (its size, transform, filter or mask region leaves nothing to draw)"));
            return;
        }

        var resolution = LoadBoundImage(image, plan.Width, plan.Height, imageLayout.Transform, selection, context, out var problem);
        if (resolution is null)
        {
            works.ForEach(w => w.Fail(SvgPositionBinding.UnavailableCode, problem!));
            return;
        }

        if (resolution.Positions is not { } positions)
        {
            works.ForEach(w => w.Fail(SvgPositionBinding.UnsupportedCode, $"the source of the image '{w.ImageId}' reports no positions"));
            return;
        }

        // The same transform the painter will use for the picture
        var surface = resolution.Surface;
        var fit = ComputePreserveAspectRatioFit(
            Vector2.Zero, new Vector2(surface.Width, surface.Height), plan.Width, plan.Height, ToCodecAspectRatio(image.AspectRatio));
        var imageToDevice = Affine.From(fit) * Affine.From(Matrix3x2.CreateTranslation(plan.X, plan.Y)) * Affine.From(imageLayout.Transform);
        foreach (var work in works)
        {
            MatchBinding(work, positions, resolution.PositionsTruncated, imageToDevice, layout[work.Element].Transform, context);
        }
    }

    /// <summary>
    ///     Loads a bound image through the host resolver, once, at the device size the painter would request, and keeps the
    ///     surface (or the fact that there is none) for the painter.
    /// </summary>
    /// <param name="image">The image.</param>
    /// <param name="width">The placement width in local units.</param>
    /// <param name="height">The placement height in local units.</param>
    /// <param name="transform">The image's accumulated transform.</param>
    /// <param name="selection">The union of the selectors of its bindings.</param>
    /// <param name="context">The render context.</param>
    /// <param name="problem">Why nothing was loaded, when the result is <see langword="null"/>.</param>
    /// <returns>The picture and its positions, or <see langword="null"/> when the picture is not drawn.</returns>
    /// <exception cref="InvalidOperationException">Thrown when the resolver throws a <see cref="FormatException"/>.</exception>
    private static ImageResolution? LoadBoundImage(
        SvgImage image,
        float width,
        float height,
        Matrix3x2 transform,
        PositionSelection selection,
        Context context,
        out string? problem)
    {
        // The painter asks nothing again for this image, whatever the outcome
        context.PreloadedImages[image] = null;

        var (pixelWidth, pixelHeight) = ComputeImageDevicePixels(width, height, transform);
        if (!context.FilterBudget.TryCharge(((long)pixelWidth * pixelHeight) + ResolverCallOverheadUnits))
        {
            problem = "the work budget of the render is used up, so the image is not drawn";
            return null;
        }

        ImageResolution? resolution;
        try
        {
            resolution = ((IImagePositionResolver)context.ImageResolver!).ResolveWithPositions(
                image.Href!.Value.Raw.Trim(), pixelWidth, pixelHeight, selection);
        }
        catch (FormatException ex)
        {
            throw new InvalidOperationException("The SVG image resolver threw a FormatException.", ex);
        }

        var surface = ChargeResolvedExcess(resolution?.Surface, pixelWidth, pixelHeight, context.FilterBudget);
        if (surface is null)
        {
            problem = "the image was not drawn (see the warnings about the image)";
            return null;
        }

        context.PreloadedImages[image] = surface;
        problem = null;
        return resolution;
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

        // Both coordinates are written together, rounded, before the element is painted; a coordinate is written as the
        // text of three decimals and read back, as the attribute of the former element renderer is
        var x = Coordinate(point.X);
        var y = Coordinate(point.Y);
        var current = context.Overrides.TryGetValue(work.Element, out var rewritten) ? rewritten : work.Element;
        context.Overrides[work.Element] = current switch
        {
            SvgLine line when work.Name == "x1y1" => line with { X1 = x, Y1 = y },
            SvgLine line => line with { X2 = x, Y2 = y },
            SvgCircle circle => circle with { Cx = x, Cy = y },
            SvgEllipse ellipse => ellipse with { Cx = x, Cy = y },
            SvgText text => text with { Position = text.Position with { X = new EquatableArray<SvgLength>([x]), Y = new EquatableArray<SvgLength>([y]) } },
            _ => current
        };
        work.Point = point;
    }

    /// <summary>Reads a coordinate back from its formatted text, as the former element renderer reads the attribute it wrote.</summary>
    /// <param name="value">The rounded coordinate.</param>
    /// <returns>The length in user units.</returns>
    private static SvgLength Coordinate(double value)
    {
        var text = FormatCoordinate(value);
        return new SvgLength(float.Parse(text, System.Globalization.CultureInfo.InvariantCulture), SvgUnit.None, null, double.Parse(text, System.Globalization.CultureInfo.InvariantCulture));
    }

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
