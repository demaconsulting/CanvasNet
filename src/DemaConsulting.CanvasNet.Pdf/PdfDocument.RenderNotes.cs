using System.Collections.ObjectModel;
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.ImageSources;
using Kit = DemaConsulting.PdfKit;

namespace DemaConsulting.CanvasNet.Pdf;

public sealed partial class PdfDocument
{
    /// <summary>
    ///     The most notes one render keeps. A page of thousands of unreadable objects would otherwise grow the list
    ///     without bound; the first notes are the ones that identify the kinds of problems, and an identical note is
    ///     recorded only once anyway (see <see cref="RecordSkipped"/>). The first unsupported-feature note is kept even
    ///     when the list is full (see <see cref="AddRenderNote"/>).
    /// </summary>
    private const int MaxRenderNotes = 100;

    /// <summary>The notes of the render in progress or the last render, in the order the problems were met.</summary>
    private readonly List<PdfRenderNote> _renderNotes = [];

    /// <summary>
    ///     Gets the notes of the last render: one for each kind of object it could not read and therefore skipped (or
    ///     painted in a simpler way), such as an image with an unsupported filter or an embedded font that could not
    ///     be loaded. Empty when everything was read. Cleared when the next render starts.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Rendering is lenient about data this library's own readers cannot handle: only the object concerned
    ///         is left out (a glyph run, an image, a shading, a pattern fill), a color space that cannot be read is
    ///         replaced by the device space with the same number of components, and a soft mask that cannot be read
    ///         is ignored (the content is painted as if no mask were set); the rest of the page is still painted.
    ///         The notes say what was left out. The public <c>Render</c> methods have no diagnostics channel, so the
    ///         notes are internal; <see cref="PdfImageSource"/> reports them as <see cref="ImageSourceDiagnostic"/>
    ///         entries, and a future diagnostics API reads them from here.
    ///     </para>
    ///     <para>
    ///         An exhausted resource limit, a missing or wrong password, a file PdfKit cannot open, a document without
    ///         pages and a page that does not exist are not noted: they throw. Not thread-safe, like the rest of the
    ///         instance.
    ///     </para>
    /// </remarks>
    internal IReadOnlyList<PdfRenderNote> RenderNotes => _renderNotes.ToArray();

    /// <summary>
    ///     Determines whether an exception means "this library's readers could not read that object" - data that is
    ///     malformed or uses an unsupported feature - as opposed to an exhausted resource limit, an internal
    ///     invariant failure or a programming error.
    /// </summary>
    /// <param name="exception">The exception caught at a skip site.</param>
    /// <returns>
    ///     <see langword="true"/> for an <see cref="UnsupportedImageFeatureException"/> or an
    ///     <see cref="InvalidDataException"/>; the skip site then leaves the object out. <see langword="false"/>
    ///     otherwise - in particular for a <see cref="PdfRenderLimitException"/> - and the exception must propagate
    ///     (an exhausted resource limit is fail-closed: a hostile file must not be able to spend unbounded work by
    ///     making every object fail one at a time).
    /// </returns>
    private static bool IsReaderFailure(Exception exception) =>
        exception is UnsupportedImageFeatureException or InvalidDataException;

    /// <summary>
    ///     Records that an object was skipped, or painted in a simpler way, because a reader could not read it.
    /// </summary>
    /// <param name="kind">
    ///     What kind of object it was: <c>font</c>, <c>image</c>, <c>image-mask</c>, <c>shading</c>, <c>pattern</c>,
    ///     <c>color-space</c>, <c>soft-mask</c> or <c>group</c>; it completes the code <c>pdf-{kind}-malformed</c> of a
    ///     malformed object.
    /// </param>
    /// <param name="consequence">What the render did instead, for example <c>an image was not drawn</c>.</param>
    /// <param name="exception">The reader failure (see <see cref="IsReaderFailure"/>) that stopped the object.</param>
    /// <remarks>
    ///     An unsupported feature keeps the feature code of its exception and is an
    ///     <see cref="ImageDiagnosticSeverity.Unsupported"/> note, so a strict caller can recognize it; anything else is
    ///     malformed data and an <see cref="ImageDiagnosticSeverity.Warning"/>. A note identical to one already
    ///     recorded is dropped (one broken font is noted once, not once for every glyph), and no more than
    ///     <see cref="MaxRenderNotes"/> are kept (plus the first unsupported-feature note, which is always kept).
    /// </remarks>
    private void RecordSkipped(string kind, string consequence, Exception exception)
    {
        // A feature the readers do not support keeps its own stable code; malformed data gets the generic one for its kind
        var (code, severity) = exception is UnsupportedImageFeatureException unsupported
            ? (unsupported.Feature, ImageDiagnosticSeverity.Unsupported)
            : ($"pdf-{kind}-malformed", ImageDiagnosticSeverity.Warning);

        // The message is one line, so a consumer can print it as is; when PdfKit raised the failure, its stable
        // code names the reason (for example format.stream-invalid) without the consumer parsing the message
        var reason = string.Join(' ', exception.Message.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)).Trim();
        var kitCode = exception.InnerException is Kit.PdfException kit ? $" [{kit.Code}]" : string.Empty;
        AddRenderNote(new PdfRenderNote(code, severity, $"{consequence}: {reason}{kitCode}"));
    }

    /// <summary>
    ///     Records that an object was skipped, or painted in a simpler way, because its data is malformed, when
    ///     there is no reader exception to take the reason from (for example a soft-mask dictionary that
    ///     lacks a required entry).
    /// </summary>
    /// <param name="kind">What kind of object it was (see <see cref="RecordSkipped"/>); the code is <c>pdf-{kind}-malformed</c>.</param>
    /// <param name="consequence">What the render did instead.</param>
    /// <param name="reason">Why the object could not be used.</param>
    private void RecordMalformed(string kind, string consequence, string reason) =>
        AddRenderNote(new PdfRenderNote($"pdf-{kind}-malformed", ImageDiagnosticSeverity.Warning, $"{consequence}: {reason}"));

    /// <summary>
    ///     Adds a note unless an identical one is already recorded or the list is full. The list is full at
    ///     <see cref="MaxRenderNotes"/> notes, but a render that met an unsupported feature always keeps the first
    ///     such note (one beyond the cap), so a strict caller (see <see cref="PdfImageSource"/>) is never told that
    ///     everything was supported just because many warnings came first.
    /// </summary>
    /// <param name="note">The note.</param>
    private void AddRenderNote(PdfRenderNote note)
    {
        if (_renderNotes.Contains(note))
        {
            return;
        }

        if (_renderNotes.Count < MaxRenderNotes
            || (note.Severity == ImageDiagnosticSeverity.Unsupported
                && !_renderNotes.Exists(n => n.Severity == ImageDiagnosticSeverity.Unsupported)))
        {
            _renderNotes.Add(note);
        }
    }
}
