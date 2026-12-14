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
///         The type is internal and never reaches a caller: <c>PdfDocument.Render</c> converts it to the documented
///         <see cref="InvalidDataException"/> (keeping this exception as the inner exception) at the public
///         boundary, so the exception contract is unchanged.
///     </para>
/// </remarks>
internal sealed class PdfRenderLimitException : InvalidOperationException
{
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
}
