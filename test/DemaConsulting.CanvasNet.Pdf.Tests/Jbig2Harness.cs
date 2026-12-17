using DemaConsulting.CanvasNet.Tests.Codecs;

namespace DemaConsulting.CanvasNet.Pdf.Tests;

/// <summary>
///     Test images and PDF builders for the <c>JBIG2Decode</c> tests: deterministic bilevel pictures, embedded JBIG2
///     streams made by the test-only encoder, and a PDF holding one such image, so a rendered pixel is exactly a decoded one.
/// </summary>
internal static class Jbig2Harness
{
    /// <summary>A text-like picture of the CCITT tests as one byte per pixel (1 = black), so both filters are tested on the same pictures.</summary>
    internal static byte[] Picture(int width, int height, string pattern = "text")
    {
        var pixels = CcittHarness.Pattern(pattern, width, height);
        var bytes = new byte[width * height];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                bytes[(y * width) + x] = (byte)(pixels[x, y] ? 1 : 0);
            }
        }

        return bytes;
    }

    /// <summary>Gets a picture as the <c>[x, y]</c> array the shared pixel assertions take.</summary>
    internal static bool[,] Expected(byte[] pixels, int width, int height) =>
        CcittHarness.Fill(width, height, (x, y) => pixels[(y * width) + x] == 1);

    /// <summary>Builds an embedded stream of one page with one generic region.</summary>
    internal static byte[] Stream(byte[] pixels, int width, int height, Jbig2TestEncoder.RegionOptions? options = null) =>
        Jbig2TestEncoder.OnePage(pixels, width, height, options ?? new Jbig2TestEncoder.RegionOptions());

    /// <summary>Formats the entries of a <c>JBIG2Decode</c> image (a gray image, or an image mask).</summary>
    internal static string ImageEntries(int width, int height, string extra = "", bool imageMask = false, string decodeParms = "") =>
        $"/Width {width} /Height {height} "
        + (imageMask ? "/ImageMask true" : "/ColorSpace /DeviceGray /BitsPerComponent 1")
        + $" {extra} /Filter /JBIG2Decode"
        + (decodeParms.Length == 0 ? string.Empty : $" /DecodeParms << {decodeParms} >>");

    /// <summary>
    ///     Builds a PDF whose page is the size of the image and shows it; <paramref name="globals"/> become object 6
    ///     (a stream) for <c>/JBIG2Globals 6 0 R</c> to name.
    /// </summary>
    internal static byte[] Pdf(int width, int height, string imageEntries, byte[] data, byte[]? globals = null, string globalsEntries = "") =>
        CcittHarness.Pdf(width, height, imageEntries, data, extraObjects: globals is null ? null : [PdfImageFixture.Stream(globalsEntries, globals)]);

    /// <summary>
    ///     Builds a PDF with one picture coded as an arithmetic generic region of <paramref name="template"/>.
    /// </summary>
    internal static byte[] PdfOf(byte[] pixels, int width, int height, int template = 0, bool typical = false, string extra = "", bool imageMask = false) =>
        Pdf(width, height, ImageEntries(width, height, extra, imageMask), Stream(pixels, width, height, new Jbig2TestEncoder.RegionOptions(Template: template, Typical: typical)));
}
