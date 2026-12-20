namespace DemaConsulting.CanvasNet.Fuzz.Targets;

/// <summary>
///     Fuzz target for the Office readers: opens a PowerPoint presentation or a Visio drawing and renders the first
///     slide or page at a small size.
/// </summary>
/// <remarks>
///     The first byte of the input selects the reader (see <see cref="OfficeSelector"/>); the rest is the file. The
///     two readers are in <see cref="PptxTarget"/> and <see cref="VsdxTarget"/> so that the test project of each
///     package can replay its own seeds without referencing the other package.
/// </remarks>
internal static class OfficeTarget
{
    /// <summary>
    ///     Opens and renders one input.
    /// </summary>
    /// <param name="data">The bytes of the input: the selector byte, then the file.</param>
    internal static void Run(ReadOnlySpan<byte> data)
    {
        if (OfficeSelector.IsPptx(data))
        {
            PptxTarget.Run(OfficeSelector.File(data));
        }
        else if (OfficeSelector.IsVsdx(data))
        {
            VsdxTarget.Run(OfficeSelector.File(data));
        }
    }
}
