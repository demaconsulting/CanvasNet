using DemaConsulting.CanvasNet.Pptx;

namespace DemaConsulting.CanvasNet.Fuzz.Targets;

/// <summary>
///     The PowerPoint half of the <c>office</c> fuzz target: opens a presentation and renders its first slide.
/// </summary>
/// <remarks>
///     Handled by design: <see cref="InvalidDataException"/> (a malformed package, a package over the limits of the
///     OPC reader, or a malformed slide) and <see cref="PptxUnsupportedFeatureException"/>. Everything else is a
///     defect. The slide is rendered at a small fixed size so that an execution stays cheap.
/// </remarks>
internal static class PptxTarget
{
    /// <summary>The width, in pixels, of the rendered slide.</summary>
    internal const int Width = 160;

    /// <summary>The height, in pixels, of the rendered slide.</summary>
    internal const int Height = 120;

    /// <summary>
    ///     Opens and renders one presentation.
    /// </summary>
    /// <param name="file">The bytes of the <c>.pptx</c> file.</param>
    internal static void Run(ReadOnlySpan<byte> file)
    {
        try
        {
            using var stream = new MemoryStream(file.ToArray(), false);
            using var document = PptxDocument.Open(stream);
            if (document.SlideCount > 0)
            {
                using var surface = document.Render(0, Width, Height);
            }
        }
        catch (InvalidDataException)
        {
            // A malformed package or slide: the documented outcome
        }
        catch (PptxUnsupportedFeatureException)
        {
            // A well-formed construct that the renderer does not have: the documented outcome
        }
    }
}
