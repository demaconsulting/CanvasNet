using DemaConsulting.CanvasNet.Canvas;

namespace DemaConsulting.CanvasNet.Pptx;

/// <summary>
///     Groups slide-rendering configuration accepted by
///     <see cref="PptxDocument.Render(int, int, int, PptxRenderOptions?)"/> and
///     <see cref="PptxDocument.Render(int, float, PptxRenderOptions?)"/>.
/// </summary>
/// <remarks>
///     This type exists as a single, extensible options parameter rather than a growing list of
///     individual <c>Render</c> arguments, so future rendering options can be added as new
///     <see langword="init"/>-only properties without another breaking change to
///     <see cref="PptxDocument"/>'s <c>Render</c> signatures - mirroring
///     <c>DemaConsulting.CanvasNet.Pdf.PdfRenderOptions</c>'s own rationale exactly. It is a
///     <see langword="sealed"/> class with <see langword="init"/>-only properties (rather than a
///     positional record) so
///     that object-initializer call sites such as
///     <c>new PptxRenderOptions { BackgroundColor = ... }</c> keep compiling unchanged whenever a
///     new option is added later.
/// </remarks>
public sealed class PptxRenderOptions
{
    /// <summary>
    ///     Creates a new <see cref="PptxRenderOptions"/> instance with
    ///     <see cref="BackgroundColor"/> set to its documented default (opaque white).
    /// </summary>
    public PptxRenderOptions()
    {
    }

    /// <summary>
    ///     The default <see cref="PptxRenderOptions"/> instance, used by <c>Render</c> whenever a
    ///     caller passes <see langword="null"/> (or omits the <c>options</c> parameter entirely) -
    ///     opaque white (see <see cref="BackgroundColor"/>'s own default).
    /// </summary>
    public static readonly PptxRenderOptions Default = new();

    /// <summary>
    ///     The color the rendered <see cref="Surface"/> is cleared to before the slide's shape
    ///     tree is painted. Defaults to opaque white (<c>R=255, G=255, B=255, A=255</c>).
    /// </summary>
    /// <remarks>
    ///     Set this to a fully transparent color (<c>new Rgba32(0, 0, 0, 0)</c>) to reproduce a
    ///     fully transparent background. A slide's own <c>&lt;p:bg&gt;</c> background fill (or,
    ///     when the slide declares none, its layout's/master's own <c>&lt;p:bg&gt;</c>) now takes
    ///     priority over this option when declared - painted across the full slide after this
    ///     clear and before the shape-tree walk (see
    ///     <see cref="PptxDocument.Render(int, int, int, PptxRenderOptions?)"/>'s remarks). This
    ///     option remains the
    ///     fallback - and the base clear color - only when none of slide/layout/master declare a
    ///     <c>&lt;p:bg&gt;</c> at all.
    /// </remarks>
    public Rgba32 BackgroundColor { get; init; } = new(255, 255, 255, 255);

    /// <summary>
    ///     When <see langword="false"/> (the default), a shape-tree element that cannot be drawn - an
    ///     unsupported feature (a preset geometry, a radial gradient, an OLE object with no preview picture, a
    ///     SmartArt diagram with no cached drawing, an unsupported chart
    ///     kind, an EMF/WMF picture) or malformed data (a bad guide reference, an undecodable image) - is
    ///     skipped: nothing at all is drawn for that one element, and the rest of the slide still renders.
    ///     When <see langword="true"/>, the first such element makes <c>Render</c> throw the exception
    ///     that describes it, as before this option existed.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         A skipped element is always all or nothing: its geometry, fills, colors, and images are
    ///         resolved before anything is drawn, so no part of it ever reaches the surface. Inside a group,
    ///         a failing child skips only that child. The same applies to the elements of the slide's
    ///         layout and master.
    ///     </para>
    ///     <para>
    ///         Failures that are not about one element are never contained, in either mode: a slide part
    ///         that cannot be read, a layout, master, or theme relationship that cannot be resolved,
    ///         cancellation, a resource limit (for example the render-wide SVG picture budget or the group
    ///         nesting depth), and out-of-memory conditions.
    ///     </para>
    ///     <para>
    ///         Rendering EMF/WMF pictures is a known gap and is reported as a skipped element in tolerant
    ///         mode (<c>"pptx-image-metafile"</c>).
    ///     </para>
    /// </remarks>
    public bool StrictUnsupportedElements { get; init; }

    /// <summary>
    ///     Optional callback invoked once for each element skipped under the default tolerant mode (see
    ///     <see cref="StrictUnsupportedElements"/>), after the element was skipped and before the next one is
    ///     drawn. Skipped-element reports are never delivered in strict mode, where the exception is thrown
    ///     instead; the non-throwing SVG raster-fallback note (see the remarks) is the one report that is
    ///     delivered in both modes.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         An element of the slide's layout or master that is skipped is reported <b>again on every slide that uses
    ///         it</b>, and on every render of such a slide (see <see cref="PptxSkippedElement.Source"/>), because each
    ///         render is independent. A placeholder of a layout or master is never drawn and so is never reported.
    ///     </para>
    ///     <para>
    ///         The codes of <see cref="PptxSkippedElement.Feature"/> are listed in one place, the section "PPTX Skipped
    ///         Elements" of the PPTX user guide (<c>docs/user_guide/canvas-net-pptx.md</c>). The
    ///         <see cref="PptxSkippedElement.Name"/> is document-controlled text: treat it as untrusted.
    ///     </para>
    ///     <para>
    ///         The callback also receives the note recorded when an SVG picture is drawn from its raster
    ///         fallback because its SVG could not be rendered (see
    ///         <see cref="PreferSvgPictures"/>): its <see cref="PptxSkippedElement.Feature"/> is
    ///         <c>"pptx-svg-picture-fallback"</c> and nothing is skipped - the picture is still drawn. That
    ///         note is delivered in strict mode too (it is never thrown).
    ///     </para>
    ///     <para>
    ///         An exception the callback throws propagates out of <c>Render</c> unchanged; this is how a
    ///         caller cancels a render from inside the callback.
    ///     </para>
    /// </remarks>
    public Action<PptxSkippedElement>? OnElementSkipped { get; init; }

    /// <summary>
    ///     When <see langword="true"/> (the default), a <c>&lt;p:pic&gt;</c> picture whose
    ///     <c>&lt;a:blip&gt;</c> carries the Microsoft SVG extension (<c>asvg:svgBlip</c> - how
    ///     PowerPoint stores an inserted SVG next to its PNG fallback) is drawn from its SVG,
    ///     rendered at the picture's device resolution so it stays crisp at any slide scale.
    ///     When <see langword="false"/>, the raster fallback <c>r:embed</c> image is drawn
    ///     instead, as legacy viewers do.
    /// </summary>
    /// <remarks>
    ///     The raster fallback is also used (and an
    ///     <see cref="OnElementSkipped"/> note with feature token
    ///     <c>"pptx-svg-picture-fallback"</c> is recorded) when the SVG part is missing or is not
    ///     a well-formed SVG, exceeds the SVG renderer's resource limits, or uses a feature the SVG
    ///     renderer reports as unsupported (for example <c>textPath</c> text). A picture that has
    ///     no raster fallback at all is always drawn from its SVG regardless of this option.
    /// </remarks>
    public bool PreferSvgPictures { get; init; } = true;

    /// <summary>
    ///     Test seam: the render-wide SVG picture budget, in pixels; <see langword="null"/> means
    ///     <c>PptxDocument.DefaultSvgPictureBudgetPixels</c>.
    /// </summary>
    internal long? SvgPictureBudgetPixels { get; init; }

    /// <summary>
    ///     Test seam: invoked with the pixels of each SVG picture render charged against the
    ///     render-wide budget.
    /// </summary>
    internal Action<long>? SvgPictureCharged { get; init; }
}
