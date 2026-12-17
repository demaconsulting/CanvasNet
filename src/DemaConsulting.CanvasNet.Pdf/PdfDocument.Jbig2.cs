using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;

namespace DemaConsulting.CanvasNet.Pdf;

public sealed partial class PdfDocument
{
    /// <summary>
    ///     The most pixels of the page the decoder may produce, as a limit of the decode (the codec's own limit counts the
    ///     bytes of the packed bitmap, which this keeps below one array).
    /// </summary>
    private const long MaxJbig2Pixels = 1L << 34;

    /// <summary>
    ///     Decodes a bare <c>/Filter /JBIG2Decode</c> image XObject (<see cref="DecodeImageSamples"/>'s own dedicated
    ///     branch, ISO 32000-1 section 7.4.7) with <see cref="Jbig2Codec"/> and composites the result through the shared
    ///     <c>/ColorSpace</c> pipeline, like a CCITT image.
    /// </summary>
    /// <param name="stream">The image stream (an image XObject, a stencil mask bridged as one, or a bridged inline image).</param>
    /// <param name="parm">The <c>/DecodeParms</c> entry of the filter, or <see langword="null"/>; it may name <c>/JBIG2Globals</c>.</param>
    /// <param name="export">
    ///     <see langword="null"/> when the renderer paints the image; otherwise the settings and report of an export.
    /// </param>
    /// <returns>The decoded image; the caller owns its raster.</returns>
    /// <remarks>
    ///     <para>
    ///         The image's <c>/Width</c> and <c>/Height</c> bound the decode (they are the limits of the page the codec may
    ///         decode, and so of the work and memory it may spend): the declared size is what the renderer and the export
    ///         charged before this call. A page that is smaller than the declared size is taken as it is, as the decoded
    ///         size of a <c>DCTDecode</c> or <c>CCITTFaxDecode</c> image is; a larger one is rejected as exceeding the limit.
    ///     </para>
    ///     <para>
    ///         JBIG2 stores black as 1 and PDF as 0 (a <c>DeviceGray</c> black), so the page is inverted: a black pixel is
    ///         the sample 0 and a white one is 1 (255 once scaled), before <c>/Decode</c> and the color conversion. The
    ///         samples are made and converted one row at a time, so the image is never held as one byte per pixel.
    ///         <c>/ColorSpace</c> defaults to <c>DeviceGray</c> and must have one component. An inline image is decoded the
    ///         same way (it cannot name globals).
    ///     </para>
    /// </remarks>
    /// <exception cref="InvalidDataException">
    ///     Thrown for malformed JBIG2 data, a page larger than the declared size, or a <c>/JBIG2Globals</c> that is not a stream.
    /// </exception>
    /// <exception cref="UnsupportedImageFeatureException">
    ///     Thrown for a JBIG2 feature the codec does not support (the message names the segment type) and for a
    ///     <c>/ColorSpace</c> with more than one component.
    /// </exception>
    private DecodedImage DecodeJbig2ImageXObject(PdfObject stream, PdfObject? parm, ImageExportContext? export)
    {
        var width = RequireIntEntry(stream, "Width");
        var height = RequireIntEntry(stream, "Height");
        export?.CheckSize(width, height);

        // The stream the filter reads, and the optional global segments the images of a document may share
        var data = GetStreamRawBytes(stream);
        var globals = ReadJbig2Globals(parm);
        var page = Jbig2Codec.Decode(data, globals, Jbig2LimitsFor(width, height, data.Length + (globals?.Length ?? 0)));
        export?.ThrowIfCancelled();

        var colorSpaceObject = stream.Get("ColorSpace");
        var colorSpace = colorSpaceObject is null
            ? PdfColorSpace.DeviceGray
            : ResolveColorSpaceValue(Resolve(colorSpaceObject));
        if (ComponentCount(colorSpace) != 1)
        {
            throw new UnsupportedImageFeatureException(
                "pdf-jbig2-colorspace",
                "JBIG2Decode images require a single-component /ColorSpace.");
        }

        if (export is not null)
        {
            export.ObserveColorSpace(colorSpace);
            NoteUnappliedColorKey(stream, colorSpace, export);
        }

        // Black is 0 and white is the largest sample (1 for an /Indexed image, whose samples are palette indices)
        var indexed = colorSpace.Kind == PdfColorSpace.Family.Indexed;
        var decodeRanges = ResolveDecodeArray(stream, 1, indexed, 1);
        var white = indexed ? (byte)1 : (byte)255;

        // Release the raster if the per-pixel conversion fails (for example an /Indexed palette lookup error), because
        // the caller never receives it in that case
        var raster = ImageRaster.Create(page.Width, page.Height, large: export is not null);
        try
        {
            var samples = new byte[page.Width];
            for (var y = 0; y < page.Height; y++)
            {
                var bits = page.GetRow(y);
                for (var x = 0; x < samples.Length; x++)
                {
                    samples[x] = (bits[x >> 3] & (0x80 >> (x & 7))) != 0 ? (byte)0 : white;
                }

                if (decodeRanges is not null)
                {
                    ApplyDecodeArray(samples, 1, decodeRanges, indexed, indexedMaxSample: 1);
                }

                var pixels = raster.GetRowSpan(y);
                for (var x = 0; x < pixels.Length; x++)
                {
                    pixels[x] = SamplesToColor(colorSpace, samples, x, 1);
                }
            }
        }
        catch
        {
            raster.Dispose();
            throw;
        }

        return new DecodedImage(raster, colorSpace.Kind == PdfColorSpace.Family.DeviceGray);
    }

    /// <summary>
    ///     Reads the <c>/JBIG2Globals</c> entry of a <c>JBIG2Decode</c> filter's parameters: the stream of segments the
    ///     image shares with others, decoded of its own filters.
    /// </summary>
    /// <param name="parm">The filter's <c>/DecodeParms</c>, or <see langword="null"/>.</param>
    /// <returns>The global segments, or <see langword="null"/> when the entry is absent.</returns>
    /// <exception cref="InvalidDataException">Thrown when the entry is not a stream, or its filters cannot be decoded.</exception>
    private byte[]? ReadJbig2Globals(PdfObject? parm)
    {
        var entry = parm?.Get("JBIG2Globals");
        if (entry is null)
        {
            return null;
        }

        var globals = Resolve(entry);
        if (globals.Kind == PdfKind.Null)
        {
            return null;
        }

        if (globals.Kind != PdfKind.Stream)
        {
            throw new InvalidDataException("/JBIG2Globals must be a stream.");
        }

        return GetStreamDecodedBytes(globals);
    }

    /// <summary>
    ///     Builds the codec limits for an image of a declared size: the page may not exceed it, and the segment and work
    ///     limits follow the data and the pixels the image may have.
    /// </summary>
    /// <param name="width">The declared width.</param>
    /// <param name="height">The declared height.</param>
    /// <param name="inputBytes">The bytes of the stream and its globals.</param>
    /// <returns>The limits.</returns>
    private static Jbig2DecoderLimits Jbig2LimitsFor(int width, int height, int inputBytes)
    {
        var defaults = Jbig2DecoderLimits.Default;
        var pixels = Math.Min((long)width * height, MaxJbig2Pixels);
        return new Jbig2DecoderLimits
        {
            MaxWidth = width,
            MaxHeight = height,
            MaxPixels = pixels,

            // The segments of the image are no longer than the image's own data; the work is a few times the page
            MaxSegmentDataBytes = Math.Max(1, inputBytes),
            MaxInputBytes = Math.Max(defaults.MaxInputBytes, inputBytes),
            MaxRegionPixels = Math.Max(defaults.MaxRegionPixels, pixels * 4),
        };
    }
}
