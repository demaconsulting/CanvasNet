namespace DemaConsulting.CanvasNet.Pptx;

/// <summary>
///     Describes one shape-tree element that <see cref="PptxDocument"/> did not draw, as reported to
///     <see cref="PptxRenderOptions.OnElementSkipped"/>.
/// </summary>
/// <remarks>
///     A skipped element draws nothing at all - not even a part of itself - and the rest of the slide is drawn
///     normally. An element that has a fallback the file carries (an OLE object's preview picture, a SmartArt
///     diagram's cached drawing) and is drawn from it is not skipped and is not reported.
/// </remarks>
/// <param name="SlideIndex">The zero-based index of the slide being rendered.</param>
/// <param name="ShapeId">The element's <c>id</c> from its <c>&lt;p:cNvPr&gt;</c>, or <see langword="null"/> when it has none.</param>
/// <param name="Name">
///     The element's <c>name</c> from its <c>&lt;p:cNvPr&gt;</c>, or <see langword="null"/> when it has none. This is
///     text from the presentation file, controlled by whoever wrote the document: treat it as <b>untrusted</b> and
///     escape or encode it before it reaches HTML, a log, a command, or a path.
/// </param>
/// <param name="Kind">The kind of element.</param>
/// <param name="Frame">
///     The element's frame in slide coordinates (see <see cref="PptxFrameEmu"/>), or <see langword="null"/> when
///     the element declares no readable frame (a placeholder that inherits its position, or a malformed
///     <c>&lt;a:xfrm&gt;</c>).
/// </param>
/// <param name="Source">The part whose shape tree holds the element.</param>
/// <param name="Exception">
///     The exception that made the element impossible to draw: a <see cref="PptxUnsupportedFeatureException"/> for a
///     feature CanvasNet does not implement, or an <see cref="InvalidDataException"/> (or an image decoder's
///     exception) for malformed data.
/// </param>
/// <param name="Feature">
///     A short, stable, machine-matchable code for the cause: <see cref="PptxUnsupportedFeatureException.Feature"/>
///     when <paramref name="Exception"/> carries one, otherwise a code the renderer assigns (for malformed data, an
///     image or chart feature that is not supported, or an unsupported feature with no code of its own). The complete
///     list of the codes that <see cref="PptxRenderOptions.OnElementSkipped"/> can report is the table in the section
///     "PPTX Skipped Elements" of the PPTX user guide (<c>docs/user_guide/canvas-net-pptx.md</c>); it is the only list.
/// </param>
public sealed record PptxSkippedElement(
    int SlideIndex,
    int? ShapeId,
    string? Name,
    PptxElementKind Kind,
    PptxFrameEmu? Frame,
    PptxSourcePart Source,
    Exception Exception,
    string Feature);
