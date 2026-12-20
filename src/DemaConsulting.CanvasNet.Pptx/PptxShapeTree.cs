using System.Numerics;
using System.Xml.Linq;
using DemaConsulting.CanvasNet.Charts;

namespace DemaConsulting.CanvasNet.Pptx;

/// <summary>
///     A single node of a slide's full shape tree (Phase 1e, extended by the Phase 2 Follow-Up
///     connector-rendering work), produced by <see cref="PptxDocument.ParseShapeTree"/>: a closed
///     hierarchy mirroring every shape kind this phase recognizes inside a
///     <c>&lt;p:spTree&gt;</c>/<c>&lt;p:grpSp&gt;</c> - a <c>&lt;p:sp&gt;</c>
///     (<see cref="PptxSpShapeNode"/>), a <c>&lt;p:pic&gt;</c> (<see cref="PptxPictureShapeNode"/>),
///     a <c>&lt;p:graphicFrame&gt;</c> (<see cref="PptxGraphicFrameShapeNode"/>), a nested
///     <c>&lt;p:grpSp&gt;</c> (<see cref="PptxGroupShapeNode"/>), a <c>&lt;p:cxnSp&gt;</c>
///     connector (<see cref="PptxConnectorShapeNode"/>), or an element that failed to parse
///     (<see cref="PptxSkippedShapeNode"/>). <c>&lt;p:contentPart&gt;</c>/any other
///     element kind are not represented at all - <see cref="PptxDocument.ParseShapeTree"/>
///     silently skips them (see its own remarks).
/// </summary>
internal abstract record PptxShapeTreeNode
{
    private protected PptxShapeTreeNode()
    {
    }
}

/// <summary>
///     A <c>&lt;p:sp&gt;</c> shape-tree node - either a placeholder shape (when
///     <paramref name="Placeholder"/> is non-null) or a freeform shape (when it is
///     <see langword="null"/>).
/// </summary>
/// <param name="ShapeElement">The raw <c>&lt;p:sp&gt;</c> element.</param>
/// <param name="Placeholder">
///     The shape's resolved <see cref="PptxPlaceholder"/> (see
///     <see cref="PptxPlaceholderParser.TryParsePlaceholder"/>), or <see langword="null"/> for a
///     freeform shape with no <c>&lt;p:nvSpPr&gt;/&lt;p:nvPr&gt;/&lt;p:ph&gt;</c> descendant.
/// </param>
internal sealed record PptxSpShapeNode(XElement ShapeElement, PptxPlaceholder? Placeholder) : PptxShapeTreeNode;

/// <summary>A <c>&lt;p:pic&gt;</c> picture-shape-tree node.</summary>
/// <param name="PicElement">The raw <c>&lt;p:pic&gt;</c> element.</param>
internal sealed record PptxPictureShapeNode(XElement PicElement) : PptxShapeTreeNode;

/// <summary>
///     A <c>&lt;p:graphicFrame&gt;</c> shape-tree node declaring a table, a chart, an OLE object
///     (drawn as its preview picture, <see cref="Preview"/>), or a SmartArt diagram (drawn from its cached
///     drawing, <see cref="Diagram"/>) -
///     exactly one of <see cref="Table"/>/<see cref="Chart"/>/<see cref="Preview"/>/<see cref="Diagram"/> is
///     non-null, by construction (see <see cref="PptxDocument.ParseShapeTree"/>'s own
///     kind dispatch). Any other kind is a <see cref="PptxSkippedShapeNode"/> instead.
/// </summary>
/// <param name="GraphicFrameElement">The raw <c>&lt;p:graphicFrame&gt;</c> element.</param>
/// <param name="Table">
///     The eagerly-parsed <see cref="PptxTable"/> (see <see cref="PptxDocument.ParseTable"/>), or
///     <see langword="null"/> when this node is a chart (<see cref="Chart"/> is non-null
///     instead).
/// </param>
/// <param name="Chart">
///     The eagerly-parsed <see cref="Charts.Chart"/> (Phase 4; see
///     <see cref="PptxDocument.ParseChart"/>), or <see langword="null"/> when this node is a
///     table (<see cref="Table"/> is non-null instead).
/// </param>
/// <param name="Preview">
///     For an OLE object frame, the preview picture the file carries
///     (<c>&lt;p:oleObj&gt;/&lt;p:pic&gt;</c>), already placed in the frame's own rectangle; the node then has
///     neither a <paramref name="Table"/> nor a <paramref name="Chart"/>. <see langword="null"/> otherwise.
/// </param>
/// <param name="Diagram">
///     For a SmartArt frame, the drawing the file caches for it; the node then has neither a
///     <paramref name="Table"/> nor a <paramref name="Chart"/>. <see langword="null"/> otherwise.
/// </param>
internal sealed record PptxGraphicFrameShapeNode(
    XElement GraphicFrameElement, PptxTable? Table, Chart? Chart,
    PptxPictureShapeNode? Preview = null, PptxDiagramDrawing? Diagram = null) : PptxShapeTreeNode;

/// <summary>
///     The cached drawing of a SmartArt diagram (<c>ppt/diagrams/drawingN.xml</c>, <c>dsp:drawing</c>): its
///     shape tree, parsed with the ordinary shape-tree walker.
/// </summary>
/// <param name="DrawingPartPath">
///     The drawing part's path; relationships of the shapes in it (a picture's image) resolve against this part's
///     own <c>.rels</c>, not the slide's.
/// </param>
/// <param name="Children">
///     The drawing's shapes, in document order. Their frames are in the child coordinate space of the drawing's
///     root group (see <paramref name="RootTransform"/>).
/// </param>
/// <param name="RootTransform">
///     The transform of the drawing's root <c>dsp:grpSpPr/a:xfrm</c> (child space to the graphic frame's own
///     coordinate space, EMU from its origin), or the identity when the root declares none.
/// </param>
internal sealed record PptxDiagramDrawing(string DrawingPartPath, IReadOnlyList<PptxShapeTreeNode> Children, Matrix3x2 RootTransform);

/// <summary>A <c>&lt;p:grpSp&gt;</c> group shape-tree node, recursively carrying its own children.</summary>
/// <param name="GroupElement">The raw <c>&lt;p:grpSp&gt;</c> element.</param>
/// <param name="ChildTransform">
///     The transform mapping this group's own child coordinate space into its parent's coordinate
///     space (see <see cref="PptxDocument.ResolveGroupChildTransform"/>). Each child node's own
///     full parent-relative transform is that child's own resolved frame transform composed with
///     this transform (child-local first, then this transform - row-vector convention).
/// </param>
/// <param name="Children">This group's immediate shape-tree children, in document order.</param>
internal sealed record PptxGroupShapeNode(XElement GroupElement, Matrix3x2 ChildTransform, IReadOnlyList<PptxShapeTreeNode> Children) : PptxShapeTreeNode;

/// <summary>
///     A <c>&lt;p:cxnSp&gt;</c> connector shape-tree node (Phase 2 Follow-Up: Connector Shape
///     Rendering) - a straight/elbow/curved line, typically drawn between two other shapes in a
///     flowchart or diagram, with no text body and (typically) no fill of its own.
/// </summary>
/// <param name="CxnSpElement">The raw <c>&lt;p:cxnSp&gt;</c> element.</param>
internal sealed record PptxConnectorShapeNode(XElement CxnSpElement) : PptxShapeTreeNode;

/// <summary>
///     A shape-tree element that could not be parsed - a <c>&lt;p:graphicFrame&gt;</c> of an unsupported or
///     malformed kind, or a <c>&lt;p:grpSp&gt;</c> whose own transform is unreadable. The failure is kept in
///     the (cached) tree rather than thrown, so it is decided per render: tolerant mode reports and skips the
///     element, strict mode rethrows <paramref name="Exception"/>.
/// </summary>
/// <param name="Element">The raw element that failed to parse.</param>
/// <param name="Kind">The kind of element.</param>
/// <param name="Exception">The containable exception that the parse threw.</param>
internal sealed record PptxSkippedShapeNode(XElement Element, PptxElementKind Kind, Exception Exception) : PptxShapeTreeNode;
