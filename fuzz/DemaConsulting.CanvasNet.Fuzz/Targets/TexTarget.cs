using System.Text;
using DemaConsulting.CanvasNet.MathMl;

namespace DemaConsulting.CanvasNet.Fuzz.Targets;

/// <summary>
///     Fuzz target for <c>DemaConsulting.CanvasNet.MathMl</c>: reads TeX math text into an equation, measures it, and
///     draws it as SVG.
/// </summary>
/// <remarks>
///     <para>
///         The limits are set far below their defaults, so that an execution stays cheap and a runaway equation (deep
///         nesting, a huge table, a heavy layout) is a clean limit error instead of a stalled machine. The input is read
///         as UTF-8 text (an invalid byte becomes the replacement character), and the display mode follows the first
///         byte, so that both modes are explored. The equation is drawn with the embedded math font and the unsupported
///         features are reported to a handler that drops them, so the run is the same on every machine.
///     </para>
///     <para>
///         Handled by design: <see cref="MathMlSyntaxException"/> (malformed text, or a structural limit),
///         <see cref="MathMlRenderException"/> (a layout or painting limit), <see cref="InvalidDataException"/> (a text
///         longer than the limit). Everything else is a defect.
///     </para>
/// </remarks>
internal static class TexTarget
{
    /// <summary>The font size, in pixels, of the drawn equation.</summary>
    internal const int FontSize = 10;

    /// <summary>
    ///     Reads, measures, and draws one input.
    /// </summary>
    /// <param name="data">The bytes of the input.</param>
    internal static void Run(ReadOnlySpan<byte> data)
    {
        var limits = new MathMlLimits
        {
            MaxTextSize = 20_000,
            MaxElements = 4_000,
            MaxNestingDepth = 64,
            MaxTokenLength = 1_000,
            MaxLayoutWork = 200_000,
            MaxPaintedGlyphs = 5_000,
            MaxDiagnostics = 32,
            MaxTableCells = 256
        };
        var display = data.Length > 0 && (data[0] & 1) == 1 ? MathMlDisplay.Block : MathMlDisplay.Inline;
        var text = Encoding.UTF8.GetString(data);

        try
        {
            var document = MathMlDocument.ParseTex(text, display, new MathMlOpenOptions { SourceName = "fuzz.tex", Limits = limits });
            var options = new MathMlRenderOptions
            {
                FontSize = FontSize,
                Limits = limits,
                WarningHandler = static _ => { },
                UnsupportedFeatureHandler = static _ => { }
            };
            var picture = document.RenderSvg(options);
            if (picture.Ascent + picture.Descent != picture.Height || picture.ToSvgText().Length == 0)
            {
                throw new InvalidOperationException("The SVG picture is inconsistent with its size.");
            }
        }
        catch (MathMlSyntaxException)
        {
            // Malformed text, or a structural limit: the documented outcome
        }
        catch (MathMlRenderException)
        {
            // A layout or painting limit: the documented outcome
        }
        catch (InvalidDataException)
        {
            // A text longer than the limit: the documented outcome
        }
    }
}
