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
    ///     When <see langword="false"/> (the default), a slide's own <c>&lt;p:pic&gt;</c> picture
    ///     shape whose media is an EMF/WMF vector metafile (not decodable by this package) is
    ///     skipped - nothing is drawn for that one picture - and the rest of the slide still
    ///     renders. When <see langword="true"/>, such a picture makes <c>Render</c> throw
    ///     <see cref="PptxUnsupportedFeatureException"/> (feature token
    ///     <c>"pptx-image-metafile"</c>), as it did before this option existed.
    /// </summary>
    /// <remarks>
    ///     Rendering EMF/WMF content is a known gap. Master/layout pictures are always skipped
    ///     regardless of this option.
    /// </remarks>
    public bool StrictUnsupportedPictures { get; init; }

    /// <summary>
    ///     Optional callback invoked once for each slide-own (or group-nested) EMF/WMF picture
    ///     skipped under the default tolerant mode, receiving the
    ///     <see cref="PptxUnsupportedFeatureException"/> that
    ///     describes the skipped picture (its <see cref="PptxUnsupportedFeatureException.Feature"/>
    ///     is <c>"pptx-image-metafile"</c>). Never invoked when
    ///     <see cref="StrictUnsupportedPictures"/> is <see langword="true"/> (the exception is
    ///     thrown instead). Master/layout pictures are skipped silently in both modes and are
    ///     never reported.
    /// </summary>
    /// <remarks>
    ///     The same callback also receives the note recorded when a slide-own (or group-nested)
    ///     SVG picture is drawn from its raster fallback because its SVG could not be rendered
    ///     (see <see cref="PreferSvgPictures"/>): its
    ///     <see cref="PptxUnsupportedFeatureException.Feature"/> is
    ///     <c>"pptx-svg-picture-fallback"</c> and nothing is skipped - the picture is still
    ///     drawn. That note is delivered in strict mode too (it is never thrown).
    /// </remarks>
    public Action<PptxUnsupportedFeatureException>? OnUnsupportedPictureSkipped { get; init; }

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
    ///     <see cref="OnUnsupportedPictureSkipped"/> note with feature token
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
