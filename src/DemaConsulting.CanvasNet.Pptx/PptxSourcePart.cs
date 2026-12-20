namespace DemaConsulting.CanvasNet.Pptx;

/// <summary>
///     The part of a presentation whose shape tree holds a <see cref="PptxSkippedElement"/>.
/// </summary>
public enum PptxSourcePart
{
    /// <summary>The slide's own shape tree.</summary>
    Slide,

    /// <summary>The shape tree of the slide's layout (drawn under the slide's content).</summary>
    Layout,

    /// <summary>The shape tree of the layout's slide master (drawn under the layout's content).</summary>
    Master,
}
