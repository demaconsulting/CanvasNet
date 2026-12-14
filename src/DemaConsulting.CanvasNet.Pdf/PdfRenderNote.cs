using DemaConsulting.CanvasNet.ImageSources;

namespace DemaConsulting.CanvasNet.Pdf;

/// <summary>
///     A note about one object a render could not read and therefore skipped, or painted in a simpler way (see
///     <c>PdfDocument.RenderNotes</c>).
/// </summary>
/// <param name="Code">
///     The stable, machine-readable code: the feature code of the <see cref="Codecs.UnsupportedImageFeatureException"/>
///     that stopped the object (for example <c>pdf-font-symbolic-not-embedded</c>), or <c>pdf-{kind}-malformed</c> for
///     data that was malformed (<c>kind</c> is <c>font</c>, <c>image</c>, <c>image-mask</c>, <c>shading</c>,
///     <c>pattern</c>, <c>color-space</c>, <c>soft-mask</c> or <c>group</c>).
/// </param>
/// <param name="Severity">
///     <see cref="ImageDiagnosticSeverity.Unsupported"/> when the object uses a feature the readers do not support,
///     otherwise <see cref="ImageDiagnosticSeverity.Warning"/> (malformed data).
/// </param>
/// <param name="Message">A single-line description of what was skipped and why.</param>
/// <remarks>
///     The type exists so the render path can record what it left out without a public diagnostics API: the notes
///     are kept internally per render, and <see cref="PdfImageSource"/> turns them into
///     <see cref="ImageSourceDiagnostic"/> entries.
/// </remarks>
internal sealed record PdfRenderNote(string Code, ImageDiagnosticSeverity Severity, string Message);
