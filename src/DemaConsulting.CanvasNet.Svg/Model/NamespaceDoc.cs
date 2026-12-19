using DemaConsulting.CanvasNet.Svg.Serialization;

namespace DemaConsulting.CanvasNet.Svg.Model;

/// <summary>
///     The <see cref="DemaConsulting.CanvasNet.Svg.Model"/> namespace is the public SVG document model: a typed,
///     spec-shaped tree that is built, loaded, saved, and rendered. An <see cref="SvgDocument"/> holds an
///     <see cref="SvgRoot"/> whose children are the node records (<see cref="SvgGroup"/>, <see cref="SvgRect"/>,
///     <see cref="SvgPath"/>, <see cref="SvgText"/>, <see cref="SvgMarker"/>, and the others), each with the properties SVG
///     defines for the element, a cascade-resolved <see cref="SvgStyle"/>, and an optional transform.
/// </summary>
/// <remarks>
///     <para>
///         <b>Immutable records.</b> Nodes, styles, and values are immutable records: set the properties with an object
///         initializer and change a node with <c>with</c>, so two documents with the same content are equal, and a rewrite
///         (a flatten, a splice) builds a new tree. References between nodes are by id (<see cref="SvgRef{T}"/>), never by
///         pointer, because cycles are legal input; resolve one with <see cref="SvgDocument.Resolve{T}(SvgRef{T})"/>. The
///         hierarchy is closed: only this assembly derives from <see cref="SvgNode"/> and <see cref="SvgPaint"/>.
///     </para>
///     <para>
///         <b>Numbers.</b> Every number of the model is a <see cref="float"/>: it matches the canvas pipeline
///         (<see cref="System.Numerics.Vector2"/>, <see cref="System.Numerics.Matrix3x2"/>, and
///         <see cref="DemaConsulting.CanvasNet.Geometry.Path"/> of the core package), so a document is drawn without
///         conversion. The renderer converts units, compares limits, and converts arcs in <see cref="double"/> and narrows
///         once. The helpers that take numbers (<see cref="SvgFactory"/>, <see cref="SvgPathBuilder"/>, and the implicit
///         conversion of a <see cref="double"/> to an <see cref="SvgLength"/>) accept <see cref="double"/> and narrow once,
///         so a caller that works in <see cref="double"/> needs no cast.
///     </para>
///     <para>
///         <b>Build, load, save, render.</b> Build a document with <see cref="SvgFactory"/> (and
///         <see cref="SvgPathBuilder"/> for path data) or from the records directly; read one with
///         <see cref="SvgDocument.Parse(string)"/> or <see cref="SvgDocument.Load(string)"/>, which are hardened and budgeted
///         (the budgets are fixed, <see cref="SvgDocument.MaxDocumentCharacters"/> among them, and a load takes no options;
///         what the model does not carry is reported on <see cref="SvgDocument.Diagnostics"/>); write it with
///         <see cref="SvgDocument.ToSvgString(SvgWriterOptions?)"/> or <see cref="SvgDocument.Save(string, SvgWriterOptions?)"/>;
///         and draw it with <see cref="SvgDocument.Render"/> or <see cref="SvgDocument.RenderOnto"/>, which apply the options and
///         limits of <see cref="SvgCodec"/>. Walk a tree with <see cref="SvgDocument.Descendants"/> and
///         <see cref="SvgNode.DescendantsAndSelf"/>. A producer that makes many elements with the same style interns the
///         styles with an <see cref="SvgStylePool"/>.
///     </para>
///     <para>
///         The written text is deterministic and semantically equal to the document, not textually equal to a source it
///         was read from: the cascade is resolved into presentation attributes, so a written file has no
///         <c>style</c> attribute and no <c>&lt;style&gt;</c> element.
///     </para>
/// </remarks>
/// <example>
///     Build a drawing, write it as SVG, and draw it onto a surface:
///     <code language="csharp">
///     using DemaConsulting.CanvasNet.Svg.Model;
///
///     var document = SvgFactory.Document(
///         200,
///         100,
///         SvgFactory.Rect(10, 10, 80, 40, SvgFactory.Style(fill: SvgPaint.Parse("#336699"), stroke: SvgPaint.None)),
///         SvgFactory.Text("Hello", 20, 80, SvgFactory.Style(fontSize: 16)));
///
///     document.Save("hello.svg");
///     using var surface = document.Render(400, 200);
///     </code>
/// </example>
internal static class NamespaceDoc
{
}
