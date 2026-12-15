namespace DemaConsulting.CanvasNet.Codecs;

/// <summary>
///     The one device CMYK to RGB conversion every CMYK source in CanvasNet uses: a CMYK JPEG
///     (<see cref="JpegCodec"/>), a CMYK JPEG 2000 image (<see cref="Jpeg2000Codec"/>) and a PDF
///     <c>DeviceCMYK</c> color or image all go through it, so the same CMYK value renders as the same RGB
///     value whichever way it arrives.
/// </summary>
/// <remarks>
///     The conversion is the standard, uncalibrated, naive formula <c>R = 255 * (1 - C) * (1 - K)</c> (and the
///     equivalent formulas for <c>G</c> and <c>B</c> from <c>M</c> and <c>Y</c>). It is not color managed. The
///     <c>DemaConsulting.CanvasNet.Pdf</c> project (an <c>InternalsVisibleTo</c> friend assembly) calls it for
///     <c>DeviceCMYK</c>. The class is internal: it is an implementation detail shared by the codecs and the
///     PDF renderer, not a public API.
/// </remarks>
internal static class CmykConversion
{
    /// <summary>
    ///     Converts a device CMYK color (each component a fraction of ink, <c>0</c> none to <c>1</c> full) to
    ///     8-bit RGB with <c>R = 255 * (1 - C) * (1 - K)</c> (and the same for <c>G</c> and <c>B</c>).
    /// </summary>
    /// <remarks>
    ///     Components outside <c>[0, 1]</c> are clamped rather than rejected, and each result is rounded to the
    ///     nearest byte.
    /// </remarks>
    /// <param name="cyan">The cyan fraction.</param>
    /// <param name="magenta">The magenta fraction.</param>
    /// <param name="yellow">The yellow fraction.</param>
    /// <param name="black">The black (key) fraction.</param>
    /// <param name="red">The red value, <c>0</c> to <c>255</c>.</param>
    /// <param name="green">The green value, <c>0</c> to <c>255</c>.</param>
    /// <param name="blue">The blue value, <c>0</c> to <c>255</c>.</param>
    internal static void ToRgb(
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

    /// <summary>
    ///     Converts 8-bit CMYK ink amounts (<c>0</c> none to <c>255</c> full) to 8-bit RGB with exactly the same
    ///     result as the floating-point overload for the values <c>c / 255.0</c> and so on, but in integer
    ///     arithmetic for per-pixel use.
    /// </summary>
    /// <remarks>
    ///     <c>255 * (1 - c / 255) * (1 - k / 255)</c> is <c>(255 - c) * (255 - k) / 255</c>, which never falls
    ///     exactly halfway between two integers (twice the product is never an odd multiple of 255), so rounding
    ///     half up gives the same byte as the floating-point path.
    /// </remarks>
    /// <param name="cyan">The cyan ink amount.</param>
    /// <param name="magenta">The magenta ink amount.</param>
    /// <param name="yellow">The yellow ink amount.</param>
    /// <param name="black">The black (key) ink amount.</param>
    /// <param name="red">The red value, <c>0</c> to <c>255</c>.</param>
    /// <param name="green">The green value, <c>0</c> to <c>255</c>.</param>
    /// <param name="blue">The blue value, <c>0</c> to <c>255</c>.</param>
    internal static void ToRgb(
        byte cyan, byte magenta, byte yellow, byte black, out byte red, out byte green, out byte blue)
    {
        var k = 255 - black;
        red = (byte)((((255 - cyan) * k) + 127) / 255);
        green = (byte)((((255 - magenta) * k) + 127) / 255);
        blue = (byte)((((255 - yellow) * k) + 127) / 255);
    }
}
