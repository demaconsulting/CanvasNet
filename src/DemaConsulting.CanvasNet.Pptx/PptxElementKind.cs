namespace DemaConsulting.CanvasNet.Pptx;

/// <summary>
///     The kind of shape-tree element a <see cref="PptxSkippedElement"/> describes.
/// </summary>
public enum PptxElementKind
{
    /// <summary>
    ///     A <c>&lt;p:graphicFrame&gt;</c>: a table, a chart, or an object CanvasNet cannot draw (OLE, SmartArt).
    /// </summary>
    GraphicFrame,

    /// <summary>
    ///     A <c>&lt;p:sp&gt;</c> shape (an auto shape, a freeform, a text box, or a placeholder), including its
    ///     geometry, fill, outline, and text.
    /// </summary>
    Shape,

    /// <summary>
    ///     A <c>&lt;p:pic&gt;</c> picture, including its image, crop, clip geometry, and outline.
    /// </summary>
    Picture,

    /// <summary>
    ///     A <c>&lt;p:grpSp&gt;</c> group whose own transform could not be resolved (so none of its children could
    ///     be placed). A failing child of a group is reported as the child, never as the group.
    /// </summary>
    Group,

    /// <summary>
    ///     A <c>&lt;p:cxnSp&gt;</c> connector, including its geometry, line, and arrowheads.
    /// </summary>
    Connector,
}
