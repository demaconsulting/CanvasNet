namespace DemaConsulting.CanvasNet.Pdf;

/// <summary>
///     Signals that a render spent a <em>resource limit</em> (a render-wide budget, a nesting depth or a decoded-size
///     bound), as opposed to meeting data one of this library's readers could not read.
/// </summary>
/// <remarks>
///     <para>
///         Rendering is lenient about unreadable objects: an image, font, shading, pattern, color space or soft mask
///         that cannot be read is skipped, noted in <c>PdfDocument.RenderNotes</c>, and rendering continues. An
///         exhausted resource limit is the opposite: it must still stop the render, because a hostile document would
///         otherwise be free to spend an unbounded amount of work one skipped object at a time. Unreadable data
///         surfaces from the readers as <see cref="InvalidDataException"/> or
///         <see cref="Codecs.UnsupportedImageFeatureException"/>, which the skip sites catch (see
///         <c>PdfDocument.IsReaderFailure</c>); this separate type is what lets a spent limit pass through every
///         skip site untouched.
///     </para>
///     <para>
///         <b>Where a caller sees it.</b> <see cref="PdfDocument.Render(int, int, int, PdfRenderOptions?)"/> (and so
///         <see cref="PdfDocument.Render(int, float, PdfRenderOptions?)"/> and <see cref="PdfImageSource"/>) converts it to
///         the documented <see cref="InvalidDataException"/> at the public boundary, so the exception contract of
///         those methods is <c>InvalidDataException</c>; this exception is that exception's
///         <see cref="Exception.InnerException"/>. A caller that must tell a spent resource limit from unreadable
///         content tests <c>exception.InnerException is PdfRenderLimitException</c> (or reads
///         <see cref="Code"/>) instead of matching a type name or the message text.
///     </para>
/// </remarks>
public sealed class PdfRenderLimitException : InvalidOperationException
{
    /// <summary>
    ///     The stable, machine-matchable code of this kind of failure.
    /// </summary>
    public const string LimitCode = "pdf-render-limit-exceeded";

    /// <summary>
    ///     Initializes a new instance of the <see cref="PdfRenderLimitException"/> class with a default message.
    /// </summary>
    public PdfRenderLimitException()
        : base("A resource limit of the PDF render was exhausted.")
    {
    }

    /// <summary>
    ///     Initializes a new instance of the <see cref="PdfRenderLimitException"/> class.
    /// </summary>
    /// <param name="message">The message naming the limit that was exhausted.</param>
    public PdfRenderLimitException(string message)
        : base(message)
    {
    }

    /// <summary>
    ///     Initializes a new instance of the <see cref="PdfRenderLimitException"/> class with the PdfKit exception
    ///     that reported the spent limit.
    /// </summary>
    /// <param name="message">The message naming the limit that was exhausted.</param>
    /// <param name="innerException">The exception that reported the limit.</param>
    public PdfRenderLimitException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>
    ///     Gets the stable machine-readable code of this kind of failure, <see cref="LimitCode"/>.
    /// </summary>
    /// <remarks>
    ///     The code is constant for the type; it lets a caller branch on one identifier instead of on the message text.
    /// </remarks>
    public string Code { get; } = LimitCode;
}
