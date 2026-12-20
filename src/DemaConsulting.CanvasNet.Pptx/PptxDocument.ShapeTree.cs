using System.Numerics;
using System.Xml.Linq;
using DemaConsulting.CanvasNet.Canvas;

namespace DemaConsulting.CanvasNet.Pptx;

/// <summary>
///     Implements the <see cref="PptxDocument"/> shape-tree walker (Phase 1e, extended by the
///     Phase 2 Follow-Up connector-rendering work and Phase 4's chart-graphic-frame dispatch):
///     recursively parses a <c>&lt;p:spTree&gt;</c>
///     (or a <c>&lt;p:grpSp&gt;</c>, whose own shape children are direct siblings of its
///     <c>&lt;p:nvGrpSpPr&gt;</c>/<c>&lt;p:grpSpPr&gt;</c> rather than a nested
///     <c>&lt;p:spTree&gt;</c>, per ECMA-376's <c>CT_GroupShape</c> content model) into a
///     <see cref="PptxShapeTreeNode"/> hierarchy, dispatching each recognized child element kind to
///     its own node type and silently skipping anything else. An element that cannot be parsed is
///     contained as a <see cref="PptxSkippedShapeNode"/> (see <see cref="IsContainable"/>).
/// </summary>
public sealed partial class PptxDocument
{
    /// <summary>
    ///     The resolvers threaded unchanged through every <see cref="ParseShapeTree"/> recursion
    ///     level - see its matching parameters.
    /// </summary>
    /// <param name="ThemeResolver">Lazily resolves the slide's theme.</param>
    /// <param name="TableStyleResolver">Lazily resolves a table style by ID, or <see langword="null"/>.</param>
    /// <param name="ColorMapResolver">Lazily resolves the effective color map, or <see langword="null"/>.</param>
    /// <param name="ResolveBlipImage">Resolves a blip to a surface, or <see langword="null"/>.</param>
    /// <param name="ResolveChartPart">Resolves a chart relationship ID to its part root, or <see langword="null"/>.</param>
    /// <param name="ResolveDiagramDrawing">
    ///     Resolves a SmartArt frame's <c>&lt;a:graphicData&gt;</c> to its cached drawing part's path and shape
    ///     tree, or <see langword="null"/> when SmartArt is not drawn.
    /// </param>
    private readonly record struct ShapeTreeParseContext(
        Func<PptxTheme> ThemeResolver,
        Func<string, XElement?>? TableStyleResolver,
        Func<PptxColorMap>? ColorMapResolver,
        Func<XElement, Surface>? ResolveBlipImage,
        Func<string, XElement>? ResolveChartPart,
        Func<XElement, (string PartPath, XElement SpTree)>? ResolveDiagramDrawing);

    /// <summary>
    ///     The maximum number of nested <c>&lt;p:grpSp&gt;</c> levels <see cref="ParseShapeTree"/>
    ///     (and, mirroring it at render time, <c>PptxDocument.Render.cs</c>'s own
    ///     <c>RenderNode</c>) will recurse into before failing closed, bounding the worst-case
    ///     call-stack depth a single, attacker-controlled shape tree can drive. 100 levels is far
    ///     beyond any legitimate PowerPoint-authored group nesting (real decks rarely nest more
    ///     than a handful of groups deep; PowerPoint's own UI makes deeper nesting increasingly
    ///     impractical to construct by hand), while still leaving comfortable headroom below the
    ///     default platform stack size - unlike the ZIP-entry-size (<see cref="Packaging.OpcPackage.MaxPartBytes"/>),
    ///     XML-character-count (<see cref="Packaging.OpcPackage.MaxXmlPartCharacters"/>), and chart cached-point-count
    ///     (<c>OpenXmlChartParser.MaxCachedPointCount</c>) caps, group-shape nesting depth has no
    ///     bound of its own: a crafted <c>.pptx</c> easily fits thousands of nested
    ///     <c>&lt;p:grpSp&gt;</c> elements within the existing ~2,000,000-character XML-part cap,
    ///     which - left unchecked - drives a <see cref="StackOverflowException"/> that cannot be
    ///     caught, crashing the process rather than a clean, fail-closed rejection. Exceeding it is a
    ///     resource-limit failure (see <see cref="CreateLimitException"/>), which element containment
    ///     never absorbs.
    /// </summary>
    private const int MaxGroupShapeNestingDepth = 100;

    /// <summary>
    ///     Walks <paramref name="spTreeOrGroupElement"/>'s immediate children in document order,
    ///     dispatching each recognized shape element to its own <see cref="PptxShapeTreeNode"/>:
    ///     <c>&lt;p:sp&gt;</c> &#8594; <see cref="PptxSpShapeNode"/> (via
    ///     <see cref="PptxPlaceholderParser.TryParsePlaceholder"/>), <c>&lt;p:pic&gt;</c> &#8594;
    ///     <see cref="PptxPictureShapeNode"/>, <c>&lt;p:graphicFrame&gt;</c> &#8594;
    ///     <see cref="PptxGraphicFrameShapeNode"/> (eagerly parsing its <c>&lt;a:graphicData&gt;</c>'s
    ///     own <c>uri</c> attribute: a chart kind, when <paramref name="resolveChartPart"/> is
    ///     non-null, is dispatched to <see cref="ParseChart"/> (Phase 4); every other kind,
    ///     including a chart when <paramref name="resolveChartPart"/> is <see langword="null"/>,
    ///     is dispatched to the pre-existing <see cref="ParseTable"/>, which itself throws
    ///     <see cref="PptxUnsupportedFeatureException"/> for any non-table kind), and
    ///     <c>&lt;p:grpSp&gt;</c> &#8594;
    ///     <see cref="PptxGroupShapeNode"/> (resolving its child transform via
    ///     <see cref="ResolveGroupChildTransform"/> and recursing into the same group element for
    ///     its own children, since a group's children are direct siblings of its own
    ///     <c>&lt;p:nvGrpSpPr&gt;</c>/<c>&lt;p:grpSpPr&gt;</c>, not wrapped in a nested
    ///     <c>&lt;p:spTree&gt;</c>), and <c>&lt;p:cxnSp&gt;</c> &#8594;
    ///     <see cref="PptxConnectorShapeNode"/> (Phase 2 Follow-Up: Connector Shape Rendering).
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         <strong>Element containment.</strong> An element whose own parse fails with a containable
    ///         exception (see <see cref="IsContainable"/>) does not abort the tree: it becomes a
    ///         <see cref="PptxSkippedShapeNode"/> that keeps the exception, and its siblings parse
    ///         normally. The tree is cached and shared by every render, so whether the failure is
    ///         reported (tolerant mode) or thrown (strict mode) is decided later, per render - see
    ///         <c>PptxDocument.Render.cs</c>. A group whose own transform fails becomes a skipped node
    ///         without its children (they cannot be placed); a child of a group that fails skips only
    ///         that child. This replaces the former master/layout-only
    ///         <c>containUnsupportedGraphicFrames</c> flag.
    ///     </para>
    ///     <para>
    ///         A failure that is not containable - a resource limit (<see cref="MaxGroupShapeNestingDepth"/>),
    ///         cancellation, out-of-memory, or a programming error - propagates unchanged.
    ///     </para>
    /// </remarks>
    /// <param name="spTreeOrGroupElement">
    ///     The <c>&lt;p:spTree&gt;</c> (slide-level) or <c>&lt;p:grpSp&gt;</c> (nested-group-level)
    ///     element whose immediate children are walked.
    /// </param>
    /// <param name="themeResolver">
    ///     Lazily invoked to resolve the slide's theme (see <see cref="GetTheme"/>) only when a
    ///     <c>&lt;p:graphicFrame&gt;</c> table is actually encountered, then threaded through to
    ///     <see cref="ParseTable"/> so its cells' fills can be resolved against theme-referenced
    ///     colors/fonts at shape-tree-build time rather than deferring theme resolution to paint
    ///     time. Deferred (rather than eagerly resolved by the caller) so slides with no tables at
    ///     all - the overwhelming majority - never require their layout/master/theme relationship
    ///     chain to be walked.
    /// </param>
    /// <param name="tableStyleResolver">
    ///     Lazily invoked (via <see cref="ParseTable"/>'s own matching parameter) only when a
    ///     <c>&lt;p:graphicFrame&gt;</c> table actually declares a non-empty
    ///     <c>&lt;a:tableStyleId&gt;</c>, to resolve it against <c>ppt/tableStyles.xml</c> - see
    ///     <see cref="TryResolveTableStyle"/>. Threaded through the recursive <c>&lt;p:grpSp&gt;</c>
    ///     self-call unchanged. Defaults to <see langword="null"/> ("no table style available").
    /// </param>
    /// <param name="colorMapResolver">
    ///     Lazily invoked (via <see cref="ParseTable"/>'s own <c>colorMap</c> parameter) only when
    ///     a <c>&lt;p:graphicFrame&gt;</c> table is actually encountered, to resolve the effective
    ///     <see cref="PptxColorMap"/> a cell's own fill/border scheme-color token should be
    ///     resolved against - see <see cref="ParseTable"/>'s own <c>colorMap</c> parameter and its
    ///     documented residual (master/layout-owned-table-only) limitation. Defaults to
    ///     <see langword="null"/> (resolving to <see cref="PptxColorMap.Default"/>).
    /// </param>
    /// <param name="resolveBlipImage">
    ///     Threaded unchanged into <see cref="ParseTable"/> and the recursive
    ///     <c>&lt;p:grpSp&gt;</c> self-call - see <see cref="ResolveFill"/>'s matching parameter.
    /// </param>
    /// <param name="resolveChartPart">
    ///     Resolves a <c>&lt;c:chart&gt;</c> element's own <c>r:id</c> relationship, scoped to the
    ///     owning slide/layout/master part, to that chart part's root <see cref="XElement"/> -
    ///     see <see cref="ParseChart"/>'s matching parameter. When a <c>&lt;p:graphicFrame&gt;</c>'s
    ///     <c>&lt;a:graphicData&gt;</c> declares a chart (its <c>uri</c> attribute ends in
    ///     <c>"/chart"</c>) and this parameter is non-null, <see cref="ParseChart"/> is called
    ///     instead of <see cref="ParseTable"/>. Defaults to <see langword="null"/> (a
    ///     <see langword="null"/> resolver falls back to <see cref="ParseTable"/> for every
    ///     <c>&lt;p:graphicFrame&gt;</c>).
    /// </param>
    /// <param name="resolveDiagramDrawing">
    ///     Resolves a SmartArt (<c>.../drawingml/2006/diagram</c>) frame's <c>&lt;a:graphicData&gt;</c> to the
    ///     path and shape tree of the drawing the file caches for it (see
    ///     <see cref="ResolveDiagramDrawingPart"/>); the shape tree is parsed by this same walker and the node
    ///     draws it inside the frame. Defaults to <see langword="null"/>: a SmartArt frame is then an
    ///     unsupported kind. An OLE (<c>.../presentationml/2006/ole</c>) frame needs no resolver: it is drawn
    ///     from its own preview picture when it has one.
    /// </param>
    /// <returns>
    ///     The recognized shape-tree nodes, in document order. Unrecognized element kinds (for
    ///     example <c>&lt;p:nvGrpSpPr&gt;</c>, <c>&lt;p:grpSpPr&gt;</c>, or
    ///     <c>&lt;p:contentPart&gt;</c>) are silently skipped - a tree-walk tolerance, not a
    ///     fail-closed feature rejection, matching the existing Phase 1b precedent of silently
    ///     excluding non-placeholder shapes from <see cref="PptxSlide.Placeholders"/>.
    /// </returns>
    /// <exception cref="InvalidDataException">
    ///     Thrown when a <c>&lt;p:grpSp&gt;</c> is nested more than <see cref="MaxGroupShapeNestingDepth"/>
    ///     levels deep (a resource limit, never contained). Every other malformed element is
    ///     contained as a <see cref="PptxSkippedShapeNode"/>.
    /// </exception>
    internal static IReadOnlyList<PptxShapeTreeNode> ParseShapeTree(
        XElement spTreeOrGroupElement, Func<PptxTheme> themeResolver, Func<string, XElement?>? tableStyleResolver = null,
        Func<PptxColorMap>? colorMapResolver = null, Func<XElement, Surface>? resolveBlipImage = null,
        Func<string, XElement>? resolveChartPart = null,
        Func<XElement, (string PartPath, XElement SpTree)>? resolveDiagramDrawing = null)
    {
        var context = new ShapeTreeParseContext(
            themeResolver, tableStyleResolver, colorMapResolver, resolveBlipImage, resolveChartPart, resolveDiagramDrawing);
        return ParseShapeTreeCore(spTreeOrGroupElement, context, 0);
    }

    /// <summary>
    ///     The recursive worker behind <see cref="ParseShapeTree"/>, threading the unchanged
    ///     resolvers through every nested <c>&lt;p:grpSp&gt;</c> level.
    /// </summary>
    /// <param name="spTreeOrGroupElement">See <see cref="ParseShapeTree"/>.</param>
    /// <param name="context">The resolvers - see <see cref="ParseShapeTree"/>'s matching parameters.</param>
    /// <param name="depth">
    ///     The number of <c>&lt;p:grpSp&gt;</c> levels already entered to reach
    ///     <paramref name="spTreeOrGroupElement"/> (<c>0</c> for the slide/layout/master's own
    ///     top-level <c>&lt;p:spTree&gt;</c>). Incremented on the recursive <c>&lt;p:grpSp&gt;</c>
    ///     call; once it would exceed <see cref="MaxGroupShapeNestingDepth"/>, that nested group's
    ///     own children are not walked and a limit <see cref="InvalidDataException"/> is thrown
    ///     instead - see <see cref="MaxGroupShapeNestingDepth"/>'s own remarks for why this bound exists.
    /// </param>
    /// <returns>The recognized shape-tree nodes, in document order.</returns>
    /// <exception cref="InvalidDataException">See <see cref="ParseShapeTree"/>.</exception>
    private static List<PptxShapeTreeNode> ParseShapeTreeCore(
        XElement spTreeOrGroupElement, ShapeTreeParseContext context, int depth)
    {
        var nodes = new List<PptxShapeTreeNode>();

        foreach (var child in spTreeOrGroupElement.Elements())
        {
            // An mc:AlternateContent holding an OLE object's graphic frame is read through its
            // mc:Fallback, the branch that carries the preview picture; any other kind is ignored.
            var element = child.Name == MarkupCompatibilityNamespace + "AlternateContent"
                ? TryGetOleFallbackFrame(child)
                : child;

            // Any other element kind (<p:nvGrpSpPr>, <p:grpSpPr>, <p:contentPart>, or anything
            // unrecognized) is silently skipped.
            if (element is null || ClassifyShapeTreeElement(element) is not { } kind)
            {
                continue;
            }

            if (kind == PptxElementKind.Group)
            {
                nodes.Add(ParseGroupNode(element, context, depth));
                continue;
            }

            try
            {
                nodes.Add(ParseLeafNode(element, kind, context, depth));
            }
            catch (Exception ex) when (IsContainable(ex))
            {
                nodes.Add(new PptxSkippedShapeNode(element, kind, ex));
            }
        }

        return nodes;
    }

    /// <summary>
    ///     Finds, inside an <c>mc:AlternateContent</c>, the OLE object's <c>&lt;p:graphicFrame&gt;</c> of its
    ///     <c>mc:Fallback</c> branch. PowerPoint writes an embedded object twice: the <c>mc:Choice</c> branch
    ///     (understood only by readers that process the VML <c>Requires</c> namespace) names the object, and the
    ///     <c>mc:Fallback</c> branch carries the same frame with the preview picture. This reader understands
    ///     none of the vendor namespaces, so it takes the fallback - but only for an OLE frame: other
    ///     alternate content stays ignored, as it always was.
    /// </summary>
    /// <param name="alternateContent">The <c>mc:AlternateContent</c> element.</param>
    /// <returns>The fallback's OLE graphic frame, or <see langword="null"/>.</returns>
    private static XElement? TryGetOleFallbackFrame(XElement alternateContent) =>
        alternateContent.Element(MarkupCompatibilityNamespace + "Fallback")?
            .Elements(PresentationNamespace + "graphicFrame")
            .FirstOrDefault(frame =>
                ((string?)frame.Element(DrawingNamespace + "graphic")?.Element(DrawingNamespace + "graphicData")?.Attribute("uri"))?
                    .EndsWith("/ole", StringComparison.Ordinal) == true);

    /// <summary>
    ///     Classifies a shape-tree child element, or returns <see langword="null"/> for an element
    ///     kind that is not a shape.
    /// </summary>
    /// <param name="element">The child element.</param>
    /// <returns>The element's kind, or <see langword="null"/>.</returns>
    private static PptxElementKind? ClassifyShapeTreeElement(XElement element)
    {
        var name = element.Name;
        if (name.Namespace != PresentationNamespace)
        {
            return null;
        }

        return name.LocalName switch
        {
            "sp" => PptxElementKind.Shape,
            "pic" => PptxElementKind.Picture,
            "graphicFrame" => PptxElementKind.GraphicFrame,
            "grpSp" => PptxElementKind.Group,
            "cxnSp" => PptxElementKind.Connector,
            _ => null,
        };
    }

    /// <summary>
    ///     Parses one non-group shape element into its node.
    /// </summary>
    /// <param name="element">The element.</param>
    /// <param name="kind">The element's kind (never <see cref="PptxElementKind.Group"/>).</param>
    /// <param name="context">See <see cref="ParseShapeTree"/>'s matching parameters.</param>
    /// <param name="depth">The number of group levels already entered.</param>
    /// <returns>The node.</returns>
    private static PptxShapeTreeNode ParseLeafNode(XElement element, PptxElementKind kind, ShapeTreeParseContext context, int depth) =>
        kind switch
        {
            PptxElementKind.Shape => new PptxSpShapeNode(element, PptxPlaceholderParser.TryParsePlaceholder(element)),
            PptxElementKind.Picture => new PptxPictureShapeNode(element),
            PptxElementKind.Connector => new PptxConnectorShapeNode(element),
            _ => ParseGraphicFrameNode(element, context, depth),
        };

    /// <summary>
    ///     Parses a <c>&lt;p:graphicFrame&gt;</c> into a table, chart, OLE-preview, or SmartArt-drawing node.
    /// </summary>
    /// <param name="graphicFrame">The <c>&lt;p:graphicFrame&gt;</c> element.</param>
    /// <param name="context">See <see cref="ParseShapeTree"/>'s matching parameters.</param>
    /// <param name="depth">The number of group levels already entered.</param>
    /// <returns>The graphic-frame node.</returns>
    /// <exception cref="PptxUnsupportedFeatureException">
    ///     Thrown for a kind that is not a table, not a supported chart, not an OLE object with a preview
    ///     picture, and not a SmartArt diagram with a cached drawing.
    /// </exception>
    /// <exception cref="InvalidDataException">Thrown when the table, chart, or drawing is malformed.</exception>
    private static PptxGraphicFrameShapeNode ParseGraphicFrameNode(XElement graphicFrame, ShapeTreeParseContext context, int depth)
    {
        var graphicData = graphicFrame.Element(DrawingNamespace + "graphic")?.Element(DrawingNamespace + "graphicData");
        var uri = (string?)graphicData?.Attribute("uri") ?? string.Empty;
        if (context.ResolveChartPart is not null && graphicData is not null && uri.EndsWith("/chart", StringComparison.Ordinal))
        {
            return new PptxGraphicFrameShapeNode(graphicFrame, Table: null, Chart: ParseChart(graphicData, context.ResolveChartPart));
        }

        // OLE object: draw the preview picture the file carries (without one, the kind is unsupported).
        if (graphicData is not null && uri.EndsWith("/ole", StringComparison.Ordinal) &&
            TryCreateOlePreview(graphicFrame, graphicData) is { } preview)
        {
            return new PptxGraphicFrameShapeNode(graphicFrame, Table: null, Chart: null, Preview: preview);
        }

        // SmartArt: draw the drawing the file caches, parsed by this same walker. Its shapes' relationships
        // belong to the drawing part, and it has no tables, charts, or nested diagrams of its own.
        if (context.ResolveDiagramDrawing is not null && graphicData is not null &&
            uri.EndsWith("/diagram", StringComparison.Ordinal))
        {
            var (drawingPartPath, spTree) = context.ResolveDiagramDrawing(graphicData);
            var drawingContext = context with { ResolveBlipImage = null, ResolveChartPart = null, ResolveDiagramDrawing = null };

            // The drawing's root group may map its child space onto the frame (off/ext with chOff/chExt),
            // exactly like a p:grpSp; without an xfrm the children are already in frame coordinates.
            var rootTransform = spTree.Element(PresentationNamespace + "grpSpPr")?.Element(DrawingNamespace + "xfrm") is { } rootXfrm
                ? ResolveGroupChildTransform(rootXfrm)
                : Matrix3x2.Identity;
            var children = ParseShapeTreeCore(spTree, drawingContext, depth + 1);
            return new PptxGraphicFrameShapeNode(
                graphicFrame, Table: null, Chart: null, Diagram: new PptxDiagramDrawing(drawingPartPath, children, rootTransform));
        }

        return new PptxGraphicFrameShapeNode(
            graphicFrame,
            ParseTable(graphicFrame, context.ThemeResolver(), context.ColorMapResolver?.Invoke(), context.TableStyleResolver, context.ResolveBlipImage),
            Chart: null);
    }

    /// <summary>
    ///     Parses a <c>&lt;p:grpSp&gt;</c> element and its children into a group node. A group whose own
    ///     transform cannot be resolved is returned as a <see cref="PptxSkippedShapeNode"/>, since its
    ///     children cannot be placed; each child is contained on its own.
    /// </summary>
    /// <param name="group">The <c>&lt;p:grpSp&gt;</c> element.</param>
    /// <param name="context">See <see cref="ParseShapeTree"/>'s matching parameters.</param>
    /// <param name="depth">The number of group levels already entered.</param>
    /// <returns>The parsed group node, or the skipped node.</returns>
    /// <exception cref="InvalidDataException">Thrown (a resource limit) when the group is nested too deeply.</exception>
    private static PptxShapeTreeNode ParseGroupNode(XElement group, ShapeTreeParseContext context, int depth)
    {
        if (depth >= MaxGroupShapeNestingDepth)
        {
            throw CreateLimitException(
                $"A <p:grpSp> element is nested beyond the maximum supported depth of {MaxGroupShapeNestingDepth} levels.");
        }

        Matrix3x2 childTransform;
        try
        {
            var groupXfrm = group.Element(PresentationNamespace + "grpSpPr")?.Element(DrawingNamespace + "xfrm") ??
                throw new InvalidDataException("A <p:grpSp> element has no <p:grpSpPr>/<a:xfrm> element.");
            childTransform = ResolveGroupChildTransform(groupXfrm);
        }
        catch (Exception ex) when (IsContainable(ex))
        {
            return new PptxSkippedShapeNode(group, PptxElementKind.Group, ex);
        }

        var children = ParseShapeTreeCore(group, context, depth + 1);
        return new PptxGroupShapeNode(group, childTransform, children);
    }
}
