using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Fonts;
using DemaConsulting.CanvasNet.Rendering;

namespace DemaConsulting.CanvasNet.Fuzz.Targets;

/// <summary>
///     Fuzz target for the TrueType font loader and the glyph rasterizer.
/// </summary>
/// <remarks>
///     <para>
///         The input is loaded with <see cref="TrueTypeFont.Load(Stream)"/> (a TrueType or OpenType SFNT file, or the
///         first face of a collection). A font that loads is used the way a renderer uses it: a fixed string is
///         measured and drawn, which looks up every glyph, reads its outline lazily, and fills it, and the font name
///         is read.
///     </para>
///     <para>
///         Handled by design: <see cref="InvalidDataException"/>, which the loader documents for a malformed font and
///         the glyph outline reader documents for a malformed glyph. Everything else is a defect.
///     </para>
/// </remarks>
internal static class FontsTarget
{
    /// <summary>The string that is drawn: Latin letters, digits, accents, and a few other scripts.</summary>
    private const string Text = "Hamburgefonstiv Qjxz 0123 \u00C4\u00D6\u00DC \u0416\u03A9 fi";

    /// <summary>
    ///     Loads and rasterizes one font.
    /// </summary>
    /// <param name="data">The bytes of the font file.</param>
    internal static void Run(ReadOnlySpan<byte> data)
    {
        try
        {
            using var stream = new MemoryStream(data.ToArray(), false);
            var font = TrueTypeFont.Load(stream);

            _ = font.GetNameInfo();
            _ = TextRenderer.MeasureText(Text, font, 24f);

            using var surface = new Surface(256, 48);
            var context = new DrawingContext(surface);
            context.DrawText(Text, 2f, 32f, TextAlign.Left, font, 24f, new Rgba32(0, 0, 0, 255));
        }
        catch (InvalidDataException)
        {
            // A malformed font or glyph: the documented outcome
        }
    }
}
