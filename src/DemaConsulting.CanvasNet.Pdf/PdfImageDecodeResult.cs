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
///         <c>unsupported-filter</c> (an image filter this decoder has no decoder for),
///         <c>unsupported-color-space</c>, <c>unsupported-bit-depth</c>, <c>unsupported-jpeg</c> (an encoding other than
///         baseline or progressive 8-bit Huffman: 12-bit, arithmetic-coded, lossless or hierarchical),
///         <c>unsupported-jpx</c>, <c>unsupported-jbig2</c> (a JBIG2 feature beyond generic, symbol dictionary, text and refinement segments, named in the reason),
///         <c>unsupported-feature</c> (anything else unsupported), <c>invalid-image-data</c> (a malformed image or object,
///         including sample data that is shorter than the image's size needs and CCITT data that is damaged beyond
///         <c>/DamagedRowsBeforeError</c>),
///         <c>invalid-compressed-data</c> (the image's <c>FlateDecode</c> data is corrupt: it is not a valid zlib stream,
///         so the samples that PdfKit could recover from it fall short of the image's size),
///         <c>invalid-pdf-data</c> (PdfKit could not read an object the image refers to),
///         <c>document-disposed</c>, <c>image-too-large</c> (beyond <see cref="PdfImageDecodeOptions.MaxPixels"/>, or more
///         pixels than one decoded image can hold), <c>limit-exceeded</c> (a decoding or PdfKit resource limit was spent)
///         and <c>out-of-memory</c>. The codes are stable: a code is never renamed or reused for another cause.
///     </para>
///     <para>
///         <strong>Reasons.</strong> <see cref="Reason"/> is a plain-language sentence for a person, and always ends with a
///         period. Its wording can change between versions; test <see cref="ReasonCode"/>, never the text.
///     </para>
///     <para>
///         A document with no usable page never gets this far: <see cref="PdfDocument.Open(Stream, string?)"/> reports it
///         with the stable code <c>pdf-no-pages</c> (see there).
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
    ///     Gets a plain-language, single-line explanation of <see cref="ReasonCode"/> that ends with a period, for example
    ///     <c>An image filter is not supported.</c>; <see langword="null"/> for a success.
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
    /// <remarks>
    ///     Every reason is a sentence that ends with a period, whatever the text a component supplied ended with: a caller
    ///     can append further text or show the reason in a list without checking its punctuation.
    /// </remarks>
    internal static PdfImageDecodeResult Failed(PdfImageDecodeStatus status, string reasonCode, string reason) =>
        new(status, null, null, 0, 0, reasonCode, EndWithPeriod(reason), []);

    /// <summary>Ends a reason with a period when it does not already end with one; trailing white space is removed.</summary>
    /// <param name="reason">The reason text.</param>
    /// <returns>The reason, ending with a period.</returns>
    internal static string EndWithPeriod(string reason)
    {
        var trimmed = reason.TrimEnd();
        return trimmed.EndsWith('.') ? trimmed : trimmed + ".";
    }
}
