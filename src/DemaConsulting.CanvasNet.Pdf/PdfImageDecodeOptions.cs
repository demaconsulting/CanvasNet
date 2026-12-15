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
    ///     (the default) for 67,108,864 pixels (8192 by 8192, the pixels of the largest surface the PDF renderer can draw
    ///     into). An image with more pixels is reported as <see cref="PdfImageDecodeStatus.TooLarge"/>.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         This is the only limit the caller controls, and it is a limit on the pixel <em>count</em>: there is no limit
    ///         on the width or height by itself, so a 20000 by 14000 image (280 million pixels) decodes when this is at least
    ///         that, and a 9000 by 1 image decodes under the default. The PNG is encoded row by row, and a decoded image
    ///         is held as four bytes per pixel (plus the samples, and a mask's pixels), so the memory a decode needs is a few
    ///         times this limit in bytes; set it to what the host can afford. One decoded image can never exceed
    ///         536,870,897 pixels (what a single array of four-byte pixels can hold), whatever this is set to.
    ///     </para>
    ///     <para>
    ///         The renderer's own limit of 8192 pixels per side (<see cref="Canvas.Surface.MaxDimension"/>) does not apply
    ///         here: <see cref="PdfImageDecoder"/> never draws the image onto a page surface.
    ///     </para>
    /// </remarks>
    public long? MaxPixels { get; init; }
}
