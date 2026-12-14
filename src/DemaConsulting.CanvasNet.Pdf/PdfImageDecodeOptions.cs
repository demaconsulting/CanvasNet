namespace DemaConsulting.CanvasNet.Pdf;

/// <summary>
///     Groups the configuration accepted by <see cref="PdfImageDecoder.Decode"/>.
/// </summary>
/// <remarks>
///     A <see langword="sealed"/> class with <see langword="init"/>-only properties, so object-initializer call sites keep
///     compiling when an option is added later. Instances are immutable once created and may be shared by any number of
///     threads.
/// </remarks>
public sealed class PdfImageDecodeOptions
{
    /// <summary>
    ///     Gets a value indicating whether an image whose JPEG (<c>DCTDecode</c>) bytes are a faithful image file on their
    ///     own is returned as those bytes (<see cref="PdfImageDecodeStatus.Passthrough"/>) instead of being decoded and
    ///     re-encoded as a PNG. Defaults to <see langword="true"/>; see <see cref="PdfImageDecoder"/> for the rule.
    /// </summary>
    public bool AllowJpegPassthrough { get; init; } = true;

    /// <summary>
    ///     Gets a value indicating whether the image's transparency becomes the alpha channel of the PNG: a soft mask
    ///     (<c>/SMask</c>, with <c>/Matte</c>), an explicit mask (<c>/Mask</c> stream), a color-key mask
    ///     (<c>/Mask</c> array) or the opacity channel of JPEG 2000 data (<c>/SMaskInData</c>). Defaults to
    ///     <see langword="true"/>. When <see langword="false"/> the image is delivered opaque (and a JPEG that has such a
    ///     mask may then be passed through).
    /// </summary>
    /// <remarks>A stencil mask (<c>/ImageMask true</c>) is its own transparency and is always decoded as such.</remarks>
    public bool ApplyMasks { get; init; } = true;

    /// <summary>
    ///     Gets the largest number of pixels a decoded image, or one of its masks, may have, or <see langword="null"/>
    ///     (the default) for the limit of the PDF renderer, which is the largest <see cref="Canvas.Surface"/>: 8192 by
    ///     8192 pixels. An image beyond it is reported as <see cref="PdfImageDecodeStatus.TooLarge"/>. The limit cannot
    ///     raise the renderer's limit of 8192 pixels on either side.
    /// </summary>
    public long? MaxPixels { get; init; }
}
