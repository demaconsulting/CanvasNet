namespace DemaConsulting.CanvasNet.Pdf;

/// <summary>
///     The outcome class of <see cref="PdfImageDecoder.Decode"/>.
/// </summary>
public enum PdfImageDecodeStatus
{
    /// <summary>
    ///     The pixels were decoded and the image was encoded as a PNG file; see
    ///     <see cref="PdfImageDecodeResult.Conversions"/> for what that changed.
    /// </summary>
    Decoded,

    /// <summary>
    ///     The image's own JPEG bytes were returned unchanged because they are a faithful image file on their own (see
    ///     <see cref="PdfImageDecoder"/> for the rule).
    /// </summary>
    Passthrough,

    /// <summary>
    ///     The image uses a feature this decoder does not support (for example a JBIG2 symbol dictionary or a 12-bit or
    ///     arithmetic-coded JPEG); <see cref="PdfImageDecodeResult.ReasonCode"/> and
    ///     <see cref="PdfImageDecodeResult.Reason"/> say which.
    /// </summary>
    Unsupported,

    /// <summary>
    ///     The image, or an object it refers to, is malformed or cannot be read (corrupt data, a missing required entry,
    ///     a damaged PDF object, a document that has been disposed).
    /// </summary>
    Invalid,

    /// <summary>
    ///     The image is larger than <see cref="PdfImageDecodeOptions.MaxPixels"/> or a decoding limit allows.
    /// </summary>
    TooLarge,
}
