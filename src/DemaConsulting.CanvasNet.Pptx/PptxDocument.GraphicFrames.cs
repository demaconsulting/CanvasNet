using System.Xml.Linq;

namespace DemaConsulting.CanvasNet.Pptx;

/// <summary>
///     Implements the fallbacks a <c>&lt;p:graphicFrame&gt;</c> of an object kind this package cannot
///     interpret carries in the file: the preview picture of an OLE object, and the cached drawing of a
///     SmartArt diagram. Both are ordinary DrawingML, so they are drawn by the existing shape-tree code.
/// </summary>
public sealed partial class PptxDocument
{
    /// <summary>The cached SmartArt drawing namespace (<c>dsp:</c>), whose shapes mirror <c>p:</c> shapes.</summary>
    private static readonly XNamespace DiagramDrawingNamespace =
        "http://schemas.microsoft.com/office/drawing/2008/diagram";

    /// <summary>The Markup Compatibility namespace (<c>mc:</c>) of <c>mc:AlternateContent</c>.</summary>
    private static readonly XNamespace MarkupCompatibilityNamespace =
        "http://schemas.openxmlformats.org/markup-compatibility/2006";

    /// <summary>The relationship type suffix of the relationship to a SmartArt diagram's cached drawing.</summary>
    private const string DiagramDrawingRelationshipSuffix = "/diagramDrawing";

    /// <summary>
    ///     Builds the preview picture node of an OLE object graphic frame: the <c>&lt;p:pic&gt;</c> inside
    ///     its <c>&lt;p:oleObj&gt;</c> (the <c>mc:Fallback</c> branch of an <c>mc:AlternateContent</c> in newer
    ///     files; the <c>mc:Choice</c> branch holds only a VML shape ID), placed in the graphic frame's own
    ///     rectangle.
    /// </summary>
    /// <remarks>
    ///     The nested picture's own <c>&lt;a:xfrm&gt;</c> is replaced by the frame's <c>&lt;p:xfrm&gt;</c>:
    ///     PowerPoint displays an OLE object in the graphic frame's rectangle, and writers do not always keep
    ///     the nested picture's copy of it in step. The picture is a clone, so the cached XML is not changed.
    /// </remarks>
    /// <param name="graphicFrame">The <c>&lt;p:graphicFrame&gt;</c> element.</param>
    /// <param name="graphicData">Its <c>&lt;a:graphicData&gt;</c> element (an OLE kind).</param>
    /// <returns>The picture node, or <see langword="null"/> when the object carries no preview picture.</returns>
    private static PptxPictureShapeNode? TryCreateOlePreview(XElement graphicFrame, XElement graphicData)
    {
        var pic = graphicData.Descendants(PresentationNamespace + "oleObj")
            .Select(oleObj => oleObj.Element(PresentationNamespace + "pic"))
            .FirstOrDefault(candidate => candidate is not null);
        if (pic is null)
        {
            return null;
        }

        var clone = new XElement(pic);
        if (graphicFrame.Element(PresentationNamespace + "xfrm") is { } frameXfrm)
        {
            var spPr = clone.Element(PresentationNamespace + "spPr");
            if (spPr is null)
            {
                spPr = new XElement(PresentationNamespace + "spPr");
                clone.Add(spPr);
            }

            spPr.Element(DrawingNamespace + "xfrm")?.Remove();
            spPr.AddFirst(new XElement(DrawingNamespace + "xfrm", frameXfrm.Attributes(), frameXfrm.Elements()));
        }

        return new PptxPictureShapeNode(clone);
    }

    /// <summary>
    ///     Finds and loads the cached drawing of a SmartArt diagram: the graphic frame's
    ///     <c>dgm:relIds/@r:dm</c> names the diagram data part, whose
    ///     <c>dsp:dataModelExt/@relId</c> names the relationship (of the part that owns the frame, or of the
    ///     data part) to the <c>diagramDrawing</c> part; its <c>dsp:spTree</c> is returned with every
    ///     <c>dsp:</c> element renamed into the <c>p:</c> namespace, so the ordinary shape-tree parser reads it
    ///     unchanged (<c>dsp:sp</c>, <c>dsp:spPr</c>, <c>dsp:txBody</c> and <c>dsp:style</c> mirror their
    ///     <c>p:</c> counterparts).
    /// </summary>
    /// <param name="ownerPartPath">The part that owns the graphic frame (slide, layout, or master).</param>
    /// <param name="graphicData">The frame's <c>&lt;a:graphicData&gt;</c> (a diagram kind).</param>
    /// <returns>The drawing part's path and its (renamed) shape tree.</returns>
    /// <exception cref="PptxUnsupportedFeatureException">
    ///     Thrown (feature <c>"pptx-graphic-frame-kind"</c>) when the diagram has no cached drawing: no data
    ///     relationship, no <c>dataModelExt</c>, or no resolvable drawing relationship.
    /// </exception>
    /// <exception cref="InvalidDataException">Thrown when the drawing part is not a well-formed <c>dsp:drawing</c>.</exception>
    private (string PartPath, XElement SpTree) ResolveDiagramDrawingPart(string ownerPartPath, XElement graphicData)
    {
        string? drawingPartPath;
        try
        {
            drawingPartPath = TryFindDiagramDrawingPart(ownerPartPath, graphicData);
        }
        catch (InvalidDataException ex)
        {
            throw NoCachedDrawing($"its relationships cannot be resolved ({ex.Message})", ex);
        }

        if (drawingPartPath is null)
        {
            throw NoCachedDrawing("it names no cached drawing part", null);
        }

        var root = LoadPartXmlRoot(drawingPartPath);
        if (root.Name != DiagramDrawingNamespace + "drawing")
        {
            throw new InvalidDataException($"Part '{drawingPartPath}' is not a <dsp:drawing> part.");
        }

        var spTree = root.Element(DiagramDrawingNamespace + "spTree") ??
            throw new InvalidDataException($"Diagram drawing '{drawingPartPath}' has no <dsp:spTree> element.");

        // Rename in place and iteratively (the root is a fresh parse): a deeply nested drawing must not
        // drive a recursive copy.
        foreach (var element in spTree.DescendantsAndSelf().ToList())
        {
            if (element.Name.Namespace == DiagramDrawingNamespace)
            {
                element.Name = PresentationNamespace + element.Name.LocalName;
            }
        }

        return (drawingPartPath, spTree);
    }

    /// <summary>Follows <c>relIds/@r:dm</c> and <c>dataModelExt/@relId</c> to the drawing part.</summary>
    /// <param name="ownerPartPath">The part that owns the graphic frame.</param>
    /// <param name="graphicData">The frame's <c>&lt;a:graphicData&gt;</c>.</param>
    /// <returns>The drawing part's path, or <see langword="null"/> when the diagram names none.</returns>
    /// <exception cref="InvalidDataException">Thrown when a relationship cannot be resolved.</exception>
    private string? TryFindDiagramDrawingPart(string ownerPartPath, XElement graphicData)
    {
        var dataRelationshipId = graphicData.Elements()
            .FirstOrDefault(element => element.Name.LocalName == "relIds")?
            .Attribute(RelationshipRefNamespace + "dm")?.Value;
        if (string.IsNullOrEmpty(dataRelationshipId))
        {
            return null;
        }

        var dataPartPath = ResolveRelationship(ownerPartPath, dataRelationshipId);
        var drawingRelationshipId = LoadPartXmlRoot(dataPartPath).Descendants()
            .FirstOrDefault(element => element.Name.LocalName == "dataModelExt")?
            .Attribute("relId")?.Value;
        if (string.IsNullOrEmpty(drawingRelationshipId))
        {
            return null;
        }

        // The relationship lives in the part that owns the frame; a data part's own relationship is accepted too.
        foreach (var source in new[] { ownerPartPath, dataPartPath })
        {
            try
            {
                if (GetRelationshipType(source, drawingRelationshipId).EndsWith(DiagramDrawingRelationshipSuffix, StringComparison.Ordinal))
                {
                    return ResolveRelationship(source, drawingRelationshipId);
                }
            }
            catch (InvalidDataException)
            {
                // Not a relationship of this part; try the next one.
            }
        }

        return null;
    }

    /// <summary>Creates the exception for a SmartArt diagram that has no usable cached drawing.</summary>
    /// <param name="reason">Why there is none.</param>
    /// <param name="inner">The exception that caused it, or <see langword="null"/>.</param>
    /// <returns>The exception to throw.</returns>
    private static PptxUnsupportedFeatureException NoCachedDrawing(string reason, Exception? inner)
    {
        var message = $"A SmartArt diagram has no cached drawing to draw: {reason}.";
        return inner is null
            ? new PptxUnsupportedFeatureException("pptx-graphic-frame-kind", message)
            : new PptxUnsupportedFeatureException("pptx-graphic-frame-kind", message, inner);
    }
}
