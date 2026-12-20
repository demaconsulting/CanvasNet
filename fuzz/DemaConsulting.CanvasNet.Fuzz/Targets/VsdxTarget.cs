using DemaConsulting.CanvasNet.Vsdx;

namespace DemaConsulting.CanvasNet.Fuzz.Targets;

/// <summary>
///     The Visio half of the <c>office</c> fuzz target: opens a drawing and renders its first page.
/// </summary>
/// <remarks>
///     Handled by design: <see cref="InvalidDataException"/> (a malformed package, a package over the limits of the
///     OPC reader, or a malformed page) and <see cref="VsdxUnsupportedFeatureException"/>. Everything else is a
///     defect. The page is rendered at a small fixed size so that an execution stays cheap.
/// </remarks>
internal static class VsdxTarget
{
    /// <summary>The width, in pixels, of the rendered page.</summary>
    internal const int Width = 160;

    /// <summary>The height, in pixels, of the rendered page.</summary>
    internal const int Height = 120;

    /// <summary>
    ///     Opens and renders one drawing.
    /// </summary>
    /// <param name="file">The bytes of the <c>.vsdx</c> file.</param>
    internal static void Run(ReadOnlySpan<byte> file)
    {
        try
        {
            using var stream = new MemoryStream(file.ToArray(), false);
            using var document = VsdxDocument.Open(stream);
            if (document.PageCount > 0)
            {
                using var surface = document.Render(0, Width, Height);
            }
        }
        catch (InvalidDataException)
        {
            // A malformed package or page: the documented outcome
        }
        catch (VsdxUnsupportedFeatureException)
        {
            // A well-formed construct that the renderer does not have: the documented outcome
        }
    }
}
