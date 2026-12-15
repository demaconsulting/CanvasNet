namespace DemaConsulting.CanvasNet.Codecs;

/// <summary>
///     The decoded component samples of a JPEG, as returned by <see cref="JpegCodec.DecodeComponents"/>: every
///     component upsampled to the full image size and interleaved, with the color transform applied but without
///     any color conversion to RGB.
/// </summary>
/// <param name="Width">The image width in pixels.</param>
/// <param name="Height">The image height in pixels.</param>
/// <param name="ComponentCount">
///     The number of components per pixel: <c>1</c> gray, <c>3</c> RGB (already converted from YCbCr unless the
///     JPEG stores RGB), or <c>4</c> CMYK (already converted from YCCK when the JPEG is YCCK).
/// </param>
/// <param name="Samples">
///     The <c>Width * Height * ComponentCount</c> samples, row-major, the components of a pixel adjacent. CMYK
///     samples are as stored in the file: an Adobe-written JPEG stores them inverted (<c>255</c> is no ink), which a
///     caller undoes itself (a PDF image does so through its <c>/Decode</c> array).
/// </param>
/// <param name="HasAdobeMarker">Whether the JPEG has an Adobe <c>APP14</c> segment (so four-component data is Adobe-inverted).</param>
/// <param name="TransformApplied">Whether a color transform (YCbCr to RGB, YCCK to CMYK) was applied to produce the samples.</param>
internal sealed record JpegComponentImage(
    int Width, int Height, int ComponentCount, byte[] Samples, bool HasAdobeMarker, bool TransformApplied);

public static partial class JpegCodec
{
    /// <summary>
    ///     Decodes a baseline or progressive 8-bit Huffman JPEG with one, three or four components to its
    ///     interleaved component samples, without converting them to RGB, so a caller that knows more than the
    ///     JPEG does (a PDF image with its <c>/Decode</c> array, <c>/ColorTransform</c> and color space) can finish
    ///     the conversion itself.
    /// </summary>
    /// <remarks>
    ///     Internal: used by the <c>DemaConsulting.CanvasNet.Pdf</c> friend assembly. <see cref="Load(Stream)"/>
    ///     shares the decoding but converts to RGB itself and undoes Adobe's inverted CMYK storage.
    /// </remarks>
    /// <param name="file">The JPEG file bytes.</param>
    /// <param name="colorTransform">
    ///     The color transform to apply when the JPEG has no Adobe <c>APP14</c> segment (an Adobe segment's transform
    ///     byte always decides, so this is ignored then): <c>0</c> none (three components are RGB, four are CMYK),
    ///     any other value the transform (three components YCbCr, four YCCK); <see langword="null"/> to use the
    ///     default (YCbCr for three components unless they are identified <c>R</c>, <c>G</c>, <c>B</c>, none for four).
    /// </param>
    /// <param name="enforceMaxDimension">
    ///     Whether a frame wider or taller than <see cref="Canvas.Surface.MaxDimension"/> is rejected (the default). A caller
    ///     that holds the samples itself, not in a surface, and bounds the size by other means passes <see langword="false"/>;
    ///     the frame is then limited only by the memory its samples need (an image whose sample count does not fit an array
    ///     fails with an <see cref="OverflowException"/>).
    /// </param>
    /// <returns>The decoded samples.</returns>
    /// <exception cref="InvalidDataException">The data is not a decodable JPEG; see <see cref="Load(Stream)"/>.</exception>
    internal static JpegComponentImage DecodeComponents(byte[] file, int? colorTransform = null, bool enforceMaxDimension = true)
    {
        ArgumentNullException.ThrowIfNull(file);
        return Decoder.ReadComponents(file, colorTransform, enforceMaxDimension);
    }
}
