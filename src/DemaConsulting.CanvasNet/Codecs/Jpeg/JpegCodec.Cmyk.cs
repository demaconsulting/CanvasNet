namespace DemaConsulting.CanvasNet.Codecs;

public static partial class JpegCodec
{
    // ================================================================================================
    // CMYK to RGB conversion
    // ================================================================================================

    /// <summary>
    ///     Converts a device CMYK color (each component a fraction of ink, <c>0</c> none to <c>1</c> full) to
    ///     8-bit RGB with the standard, uncalibrated, naive formula <c>R = 255 * (1 - C) * (1 - K)</c> (and
    ///     the equivalent formulas for <c>G</c> and <c>B</c> from <c>M</c> and <c>Y</c>).
    /// </summary>
    /// <remarks>
    ///     This is the one conversion every CMYK source in CanvasNet uses, so a CMYK JPEG
    ///     (<see cref="Load(Stream)"/>) and a PDF <c>DeviceCMYK</c> color or image agree: the
    ///     <c>DemaConsulting.CanvasNet.Pdf</c> project (an <c>InternalsVisibleTo</c> friend assembly) calls it for
    ///     <c>DeviceCMYK</c>. It is not color managed. Components outside <c>[0, 1]</c> are clamped rather than
    ///     rejected, and each result is rounded to the nearest byte.
    /// </remarks>
    /// <param name="cyan">The cyan fraction.</param>
    /// <param name="magenta">The magenta fraction.</param>
    /// <param name="yellow">The yellow fraction.</param>
    /// <param name="black">The black (key) fraction.</param>
    /// <param name="red">The red value, <c>0</c> to <c>255</c>.</param>
    /// <param name="green">The green value, <c>0</c> to <c>255</c>.</param>
    /// <param name="blue">The blue value, <c>0</c> to <c>255</c>.</param>
    internal static void CmykToRgb(
        double cyan, double magenta, double yellow, double black, out byte red, out byte green, out byte blue)
    {
        var c = Math.Clamp(cyan, 0.0, 1.0);
        var m = Math.Clamp(magenta, 0.0, 1.0);
        var y = Math.Clamp(yellow, 0.0, 1.0);
        var k = Math.Clamp(black, 0.0, 1.0);

        red = (byte)Math.Clamp(Math.Round(255.0 * (1 - c) * (1 - k)), 0, 255);
        green = (byte)Math.Clamp(Math.Round(255.0 * (1 - m) * (1 - k)), 0, 255);
        blue = (byte)Math.Clamp(Math.Round(255.0 * (1 - y) * (1 - k)), 0, 255);
    }
}
