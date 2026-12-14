namespace DemaConsulting.CanvasNet.Pdf;

/// <summary>
///     A change <see cref="PdfImageDecoder"/> made to an image that a consumer may want to know about: a lossy or
///     approximating step such as a color-space conversion or a reduction of the bit depth.
/// </summary>
/// <param name="Code">
///     A stable, machine-readable code, for example <c>cmyk-to-rgb</c>. The codes are listed in the remarks of
///     <see cref="PdfImageDecoder"/>.
/// </param>
/// <param name="Text">A plain-language description, for example <c>CMYK converted to RGB</c>.</param>
public sealed record PdfImageConversion(string Code, string Text);
