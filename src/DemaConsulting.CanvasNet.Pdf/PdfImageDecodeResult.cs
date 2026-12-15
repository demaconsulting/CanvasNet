namespace DemaConsulting.CanvasNet.Pdf;

/// <summary>
///     The outcome of <see cref="PdfImageDecoder.Decode"/>: the encoded image file when the image could be delivered, or
///     the stable reason when it could not.
/// </summary>
/// <remarks>
///     <para>
///         An instance is immutable and may be shared by any number of threads. <see cref="Data"/> is the instance's own
///         array; do not modify it.
///     </para>
///     <para>
///         <strong>Reason codes.</strong> When <see cref="Status"/> is not a success, <see cref="ReasonCode"/> is one of:
///         <c>unsupported-filter</c> (an image filter this decoder has no decoder for, such as <c>JBIG2Decode</c>),
///         <c>unsupported-color-space</c>, <c>unsupported-bit-depth</c>, <c>unsupported-jpeg</c> (CMYK or YCCK JPEG data,
///         an encoding other than baseline or progressive 8-bit Huffman, or RGB components marked as such),
///         <c>unsupported-jpx</c>,
///         <c>unsupported-feature</c> (anything else unsupported), <c>invalid-image-data</c> (a malformed image or object,
///         including CCITT data that is damaged beyond <c>/DamagedRowsBeforeError</c>),
///         <c>invalid-pdf-data</c> (PdfKit could not read an object the image refers to),
///         <c>document-disposed</c>, <c>image-too-large</c> (beyond <see cref="PdfImageDecodeOptions.MaxPixels"/> or the
///         size of a surface), <c>limit-exceeded</c> (a decoding or PdfKit resource limit was spent) and
///         <c>out-of-memory</c>.
///     </para>
/// </remarks>
public sealed class PdfImageDecodeResult
{
    private PdfImageDecodeResult(
        PdfImageDecodeStatus status,
        byte[]? data,
        string? mediaType,
        int width,
        int height,
        string? reasonCode,
        string? reason,
        IReadOnlyList<PdfImageConversion> conversions)
    {
        Status = status;
        Data = data;
        MediaType = mediaType;
        Width = width;
        Height = height;
        ReasonCode = reasonCode;
        Reason = reason;
        Conversions = conversions;
    }

    /// <summary>Gets the outcome class.</summary>
    public PdfImageDecodeStatus Status { get; }

    /// <summary>
    ///     Gets the complete image file: a PNG for <see cref="PdfImageDecodeStatus.Decoded"/>, the original JPEG bytes
    ///     for <see cref="PdfImageDecodeStatus.Passthrough"/>; <see langword="null"/> for every other status.
    /// </summary>
    public byte[]? Data { get; }

    /// <summary>
    ///     Gets the media type of <see cref="Data"/>: <c>image/png</c> or <c>image/jpeg</c>; <see langword="null"/> when
    ///     there is no data.
    /// </summary>
    public string? MediaType { get; }

    /// <summary>Gets the width in pixels of the produced image; <c>0</c> when there is none.</summary>
    public int Width { get; }

    /// <summary>Gets the height in pixels of the produced image; <c>0</c> when there is none.</summary>
    public int Height { get; }

    /// <summary>
    ///     Gets a stable, machine-readable code that says why the image was not delivered (see the remarks of this type
    ///     for the list); <see langword="null"/> for <see cref="PdfImageDecodeStatus.Decoded"/> and
    ///     <see cref="PdfImageDecodeStatus.Passthrough"/>.
    /// </summary>
    public string? ReasonCode { get; }

    /// <summary>
    ///     Gets a plain-language, single-line explanation of <see cref="ReasonCode"/>, for example
    ///     <c>JBIG2Decode is not supported</c>; <see langword="null"/> for a success.
    /// </summary>
    public string? Reason { get; }

    /// <summary>
    ///     Gets what the decoder changed to deliver the image (a color-space conversion, a reduction of the bit depth, a
    ///     mask that was scaled, ...); empty when the image is delivered exactly. The codes are listed in the remarks of
    ///     <see cref="PdfImageDecoder"/>. Never <see langword="null"/>.
    /// </summary>
    public IReadOnlyList<PdfImageConversion> Conversions { get; }

    /// <summary>Creates the result of an image that was decoded to a PNG file.</summary>
    internal static PdfImageDecodeResult Decoded(byte[] png, int width, int height, IReadOnlyList<PdfImageConversion> conversions) =>
        new(PdfImageDecodeStatus.Decoded, png, "image/png", width, height, null, null, conversions);

    /// <summary>Creates the result of a JPEG that was passed through unchanged.</summary>
    internal static PdfImageDecodeResult PassedThrough(byte[] jpeg, int width, int height, IReadOnlyList<PdfImageConversion> conversions) =>
        new(PdfImageDecodeStatus.Passthrough, jpeg, "image/jpeg", width, height, null, null, conversions);

    /// <summary>Creates the result of an image that could not be delivered.</summary>
    internal static PdfImageDecodeResult Failed(PdfImageDecodeStatus status, string reasonCode, string reason) =>
        new(status, null, null, 0, 0, reasonCode, reason, []);
}
