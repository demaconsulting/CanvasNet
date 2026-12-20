using DemaConsulting.CanvasNet.Codecs;

namespace DemaConsulting.CanvasNet.Fuzz.Targets;

/// <summary>
///     Fuzz target for the core image decoders: PNG, JPEG, JPEG 2000, TIFF, BMP, and GIF.
/// </summary>
/// <remarks>
///     <para>
///         The input is decoded through the public entry point <see cref="ImageDecoder.Load(ReadOnlySpan{byte})"/>,
///         which sniffs the format from the first bytes; an input without a known signature is the documented
///         <see cref="InvalidDataException"/> and ends there. The mutations of libFuzzer find the signatures quickly,
///         because the seeds hold one file of each format.
///     </para>
///     <para>
///         Handled by design: <see cref="InvalidDataException"/> (malformed data, or a limit of the codec) and
///         <see cref="UnsupportedImageFeatureException"/> (well formed, but a feature the decoder does not have).
///         Everything else is a defect. To keep an execution cheap, an image whose header declares more than
///         <see cref="MaxPixels"/> pixels is not decoded: the header probe (<c>GetInfo</c>, which never allocates the
///         pixels) is the documented way to triage such an image, and the large allocation would only measure the
///         memory of the machine.
///     </para>
/// </remarks>
internal static class CodecsTarget
{
    /// <summary>The largest image, in pixels, that the target decodes (2048 by 2048).</summary>
    internal const long MaxPixels = 2048L * 2048L;

    /// <summary>
    ///     Decodes one input.
    /// </summary>
    /// <param name="data">The bytes of the input.</param>
    internal static void Run(ReadOnlySpan<byte> data)
    {
        var format = ImageFormats.Detect(data);
        if (format is null)
        {
            return;
        }

        try
        {
            if (ExceedsBudget(data, format.Value))
            {
                return;
            }

            using var surface = ImageDecoder.Load(data);
        }
        catch (InvalidDataException)
        {
            // A malformed image: the documented outcome
        }
        catch (UnsupportedImageFeatureException)
        {
            // A well-formed image that uses a feature the decoder does not have: the documented outcome
        }
    }

    /// <summary>
    ///     Determines whether the header of an image declares more pixels than <see cref="MaxPixels"/>.
    /// </summary>
    /// <param name="data">The bytes of the image.</param>
    /// <param name="format">The format of the image.</param>
    /// <returns>True when the image is too large to decode.</returns>
    /// <exception cref="InvalidDataException">Thrown when the header is malformed.</exception>
    /// <exception cref="UnsupportedImageFeatureException">Thrown when the header uses an unsupported feature.</exception>
    private static bool ExceedsBudget(ReadOnlySpan<byte> data, ImageFormat format)
    {
        using var stream = new MemoryStream(data.ToArray(), false);
        var info = format switch
        {
            ImageFormat.Png => PngCodec.GetInfo(stream),
            ImageFormat.Jpeg => JpegCodec.GetInfo(stream),
            ImageFormat.Gif => GifCodec.GetInfo(stream),
            ImageFormat.Bmp => BmpCodec.GetInfo(stream),
            ImageFormat.Tiff => TiffCodec.GetInfo(stream),
            _ => Jpeg2000Codec.GetInfo(stream)
        };

        return (long)info.Width * info.Height > MaxPixels;
    }
}
