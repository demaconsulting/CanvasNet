namespace DemaConsulting.CanvasNet.Fuzz.Targets;

/// <summary>
///     The selector byte of the <c>office</c> fuzz target.
/// </summary>
/// <remarks>
///     The input of the <c>office</c> target is one selector byte followed by the file: an even selector means a
///     PowerPoint presentation (<c>.pptx</c>) and an odd one a Visio drawing (<c>.vsdx</c>). A single byte lets the
///     fuzzer switch between the two readers and keeps the seeds of both in one corpus. The replay tests of the two
///     packages share this class, so each of them replays the seeds of its own format.
/// </remarks>
internal static class OfficeSelector
{
    /// <summary>
    ///     Determines whether an <c>office</c> input is a PowerPoint presentation.
    /// </summary>
    /// <param name="data">The input, selector byte first.</param>
    /// <returns>True for a presentation; false for a drawing or an empty input.</returns>
    internal static bool IsPptx(ReadOnlySpan<byte> data) => data.Length > 0 && (data[0] & 1) == 0;

    /// <summary>
    ///     Determines whether an <c>office</c> input is a Visio drawing.
    /// </summary>
    /// <param name="data">The input, selector byte first.</param>
    /// <returns>True for a drawing; false for a presentation or an empty input.</returns>
    internal static bool IsVsdx(ReadOnlySpan<byte> data) => data.Length > 0 && (data[0] & 1) == 1;

    /// <summary>
    ///     Gets the file of an <c>office</c> input.
    /// </summary>
    /// <param name="data">The input, selector byte first.</param>
    /// <returns>The bytes after the selector byte; empty for an empty input.</returns>
    internal static ReadOnlySpan<byte> File(ReadOnlySpan<byte> data) => data.Length > 0 ? data[1..] : data;
}
