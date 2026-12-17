using System.Numerics;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;

namespace DemaConsulting.CanvasNet.Pdf;

public sealed partial class PdfDocument
{
    /// <summary>
    ///     The maximum number of nested <c>/Subtype /Form</c> XObject invocations a soft-mask group may
    ///     start (see <c>PdfDocument.SoftMask.cs</c>) before failing closed, bounding both pathological
    ///     (self-referencing) Form content and the native call-stack depth of nested interpreter runs.
    /// </summary>
    private const int MaxFormNestingDepth = 12;

    /// <summary>
    ///     The current nesting depth of the soft-mask groups and tiling cells being interpreted; reset to
    ///     <c>0</c> at the start of every render.
    /// </summary>
    private int _formNestingDepth;

    /// <summary>
    ///     Reads a <c>/Subtype /Form</c> XObject's optional <c>/Matrix</c> entry: the identity
    ///     matrix when absent, otherwise an array of exactly 6 numbers interpreted exactly like
    ///     the <c>cm</c> operator's 6 operands.
    /// </summary>
    /// <param name="formStream">The already-resolved <c>/Subtype /Form</c> stream object.</param>
    /// <returns>The Form's declared matrix, or <see cref="Matrix3x2.Identity"/> when absent.</returns>
    /// <exception cref="InvalidDataException">
    ///     Thrown when <c>/Matrix</c> is present but is not an array of exactly 6 numbers.
    /// </exception>
    private Matrix3x2 ReadFormMatrix(PdfObject formStream) => ReadOptionalMatrix(formStream);

    /// <summary>
    ///     Reads a dictionary's optional <c>/Matrix</c>-style entry: the identity matrix when
    ///     absent, otherwise an array of exactly 6 numbers interpreted exactly like the
    ///     <c>cm</c> operator's 6 operands. Shared by <see cref="ReadFormMatrix"/> (a Form
    ///     XObject's own <c>/Matrix</c>) and the Pattern-space <c>/Matrix</c> resolution in
    ///     <c>PdfDocument.Patterns.cs</c>, so both parse the exact same array shape via one
    ///     implementation.
    /// </summary>
    /// <param name="dictionary">The already-resolved dictionary (or stream) object.</param>
    /// <param name="key">The dictionary key to read. Defaults to <c>"Matrix"</c>.</param>
    /// <returns>The declared matrix, or <see cref="Matrix3x2.Identity"/> when absent.</returns>
    /// <exception cref="InvalidDataException">
    ///     Thrown when the entry is present but is not an array of exactly 6 numbers.
    /// </exception>
    private Matrix3x2 ReadOptionalMatrix(PdfObject dictionary, string key = "Matrix")
    {
        var matrixEntry = dictionary.Get(key);
        if (matrixEntry is null)
        {
            return Matrix3x2.Identity;
        }

        var resolved = Resolve(matrixEntry);
        if (resolved.Kind != PdfKind.Array || resolved.Items.Count != 6)
        {
            throw new InvalidDataException($"/{key} must be an array of exactly 6 numbers.");
        }

        var values = new double[6];
        for (var i = 0; i < 6; i++)
        {
            var item = Resolve(resolved.Items[i]);
            if (item.Kind != PdfKind.Number)
            {
                throw new InvalidDataException($"/{key} entries must all be numbers.");
            }

            values[i] = item.Number;
        }

        return new Matrix3x2(
            (float)values[0],
            (float)values[1],
            (float)values[2],
            (float)values[3],
            (float)values[4],
            (float)values[5]);
    }

    /// <summary>
    ///     Decodes an image XObject stream into a <see cref="Surface"/> of its declared
    ///     <c>/Width</c> x <c>/Height</c>: opaque unless the image has an <c>/SMask</c> (or JPX
    ///     opacity channel), which supplies the alpha channel.
    /// </summary>
    /// <remarks>
    ///     A <c>/Filter /DCTDecode</c> image (and no other filter) is decoded directly via
    ///     <see cref="Codecs.JpegCodec.Load(Stream)"/> against the stream's raw bytes, trusting
    ///     the decoded <see cref="Surface"/>'s own width/height over the PDF <c>/Width</c>/
    ///     <c>/Height</c> entries (a documented leniency: a mismatch is tolerated, not rejected).
    ///     A <c>/Filter /CCITTFaxDecode</c> image (and no other filter) is likewise decoded
    ///     directly via <see cref="DecodeCcittFax"/> against the stream's raw bytes: ITU-T T.6
    ///     Group 4 (<c>/DecodeParms /K</c> negative) and ITU-T T.4 Group 3 (<c>/K</c> <c>0</c>,
    ///     one-dimensional; <c>/K</c> positive, mixed one- and two-dimensional), with
    ///     <c>/EndOfLine</c>, <c>/EncodedByteAlign</c> and <c>/DamagedRowsBeforeError</c> (a repaired
    ///     row is noted in <see cref="RenderNotes"/>). The decoded samples are still routed through the general
    ///     <c>/ColorSpace</c> pipeline below (unlike <c>DCTDecode</c>, which never touches it),
    ///     using <c>/DecodeParms</c>'s own <c>/Columns</c> and the decoded row count (the
    ///     resolved <c>/Rows</c>, or, when it is absent, the rows the data holds up to the image's <c>/Height</c>) - not
    ///     <c>/Width</c>/<c>/Height</c> - as the authoritative surface
    ///     dimensions, mirroring <c>DCTDecode</c>'s
    ///     own "trust the decoder's own dimensions" leniency; <c>/ColorSpace</c> defaults to
    ///     <c>DeviceGray</c> when absent (CCITT images conventionally omit it), and any resolved
    ///     color space with more than 1 component is rejected. <c>/EndOfBlock</c> true makes the
    ///     <c>EOFB</c>/<c>RTC</c> marker end the data (a missing one is tolerated); false makes decoding stop only
    ///     after the declared row count or at the end of the data. Every other supported
    ///     case decodes via the general <c>FlateDecode</c>(+predictor) pipeline and interprets
    ///     the resulting raw samples per <c>/ColorSpace</c> (device color spaces, <c>/ICCBased</c>,
    ///     and <c>/Indexed</c> - see <see cref="PdfColorSpace"/>) and <c>/BitsPerComponent</c>
    ///     (<c>1</c>, <c>2</c>, <c>4</c>, <c>8</c> or <c>16</c>; 16-bit samples keep their high
    ///     byte, and <c>/Indexed</c> images may not be 16-bit). A <c>/Filter /JPXDecode</c> image (and no other filter) is decoded
    ///     by <see cref="DecodeJpxImageXObject"/>. An explicit <c>/SMask</c> image (any supported
    ///     encoding, including <c>JPXDecode</c>) supplies the alpha channel, resampled to the
    ///     base image with bilinear resampling when the sizes differ (the mask must be a single-component,
    ///     non-<c>/Indexed</c> image and is multiplied into the base surface in place); the
    ///     <c>/Decode</c> array is applied to the samples of every encoding (including soft-mask
    ///     images and <c>DCTDecode</c> images, including 4-channel CMYK/YCCK JPEGs, whose samples are the stored ones
    ///     (an Adobe JPEG stores CMYK inverted, which is what the <c>/Decode [1 0 1 0 1 0 1 0]</c> producers write
    ///     undoes); a <c>DCTDecode</c> <c>/DecodeParms /ColorTransform</c> of <c>0</c> or <c>1</c> applies only to a JPEG without an Adobe
    ///     <c>APP14</c> marker (a marker's transform byte decides otherwise; see <see cref="DecodeDctImageXObject"/>), and a
    ///     4-channel JPEG is converted
    ///     through <c>/ColorSpace</c> (<c>DeviceCMYK</c>, <c>ICCBased</c> with 4 components, or a 4-component
    ///     <c>Separation</c>/<c>DeviceN</c>; any other space is replaced by <c>DeviceCMYK</c>); a <c>/Mask</c> color-key array
    ///     (ISO 32000-1 8.9.6.4) makes pixels whose raw component values all fall within the
    ///     inclusive ranges transparent (ignored when the image has an <c>/SMask</c>, and when
    ///     malformed; applied to the general sample pipeline only, not to <c>DCTDecode</c>,
    ///     <c>JPXDecode</c>, or <c>CCITTFaxDecode</c> images); a <c>/Mask</c> stencil-mask stream and
    ///     <c>/Matte</c> are never consulted, a documented limitation. JPEG 2000 is never
    ///     decoded from an inline image: <see cref="BridgeInlineImage"/> rejects an inline image with
    ///     <c>JPXDecode</c>, which satisfies the
    ///     specification's restriction of <c>JPXDecode</c> to image XObjects. An <c>/SMask</c> that cannot be read
    ///     (not an image, an unsupported encoding, not single-component gray) does not fail the image: it is ignored,
    ///     noted in <see cref="RenderNotes"/>, and the image is returned fully opaque.
    /// </remarks>
    /// <exception cref="InvalidDataException">
    ///     Thrown when <c>/Width</c>/<c>/Height</c> is missing, not a number, or not positive,
    ///     when <c>/ColorSpace</c> is missing (for a non-<c>CCITTFaxDecode</c>/non-<c>JPXDecode</c> image), when
    ///     <c>DCTDecode</c> or <c>JPXDecode</c> is combined with any other filter, when
    ///     <c>CCITTFaxDecode</c> is
    ///     combined with any other filter, or propagated from <see cref="DecodeCcittFax"/> for a
    ///     malformed/truncated CCITT bit stream.
    /// </exception>
    /// <exception cref="UnsupportedImageFeatureException">
    ///     Thrown when <c>/ColorSpace</c> names an unsupported color space, when
    ///     <c>/BitsPerComponent</c> is not <c>1</c>/<c>2</c>/<c>4</c>/<c>8</c>/<c>16</c> (for a non-<c>DCTDecode</c>/non-
    ///     <c>CCITTFaxDecode</c> image), when a <c>CCITTFaxDecode</c> image's resolved
    ///     <c>/ColorSpace</c> has more than 1 component.
    /// </exception>
    private Surface DecodeImageXObject(PdfObject stream)
    {
        var surface = DecodeImageSamples(stream).Surface;
        var softMaskEntry = stream.Get("SMask");
        if (softMaskEntry is null)
        {
            return surface;
        }

        try
        {
            ApplyImageSoftMask(surface, softMaskEntry);
            return surface;
        }
        catch (Exception ex) when (IsReaderFailure(ex))
        {
            // An /SMask that cannot be read (not an image, an unsupported encoding, not single-component gray) is
            // ignored: the image is painted fully opaque, as if it had no mask (the specification gives no other
            // fallback). The base image is untouched, since the mask is multiplied in only as the last step.
            RecordSkipped("image-mask", "an image's soft mask was ignored and the image was painted without it", ex);
            return surface;
        }
        catch
        {
            surface.Dispose();
            throw;
        }
    }

    /// <summary>
    ///     Reads an image's <c>/SMask</c> entry, decodes the soft-mask image and multiplies its luminosity into the
    ///     alpha channel of <paramref name="surface"/>.
    /// </summary>
    /// <param name="surface">The decoded image; its alpha channel is modified in place.</param>
    /// <param name="softMaskEntry">The image's <c>/SMask</c> entry (possibly an indirect reference).</param>
    /// <exception cref="InvalidDataException">
    ///     Thrown when the entry is not an image XObject stream or is not a single-component gray image, or
    ///     propagated from <see cref="DecodeImageSamples"/>.
    /// </exception>
    /// <exception cref="UnsupportedImageFeatureException">Propagated from <see cref="DecodeImageSamples"/>.</exception>
    private void ApplyImageSoftMask(Surface surface, PdfObject softMaskEntry)
    {
        var softMask = Resolve(softMaskEntry);
        if (softMask.Kind != PdfKind.Stream)
        {
            throw new InvalidDataException("Image XObject /SMask must be an image XObject stream.");
        }

        if (GetNameValue(softMask, "Subtype") != "Image")
        {
            throw new InvalidDataException("Image XObject /SMask must be an image XObject (/Subtype /Image).");
        }

        // The soft-mask image is decoded through exactly the same sample pipeline (including
        // JPXDecode and /Decode) but its own /SMask, if any, is never consulted (no nested masks).
        var mask = DecodeImageSamples(softMask);
        using var maskSurface = mask.Surface;
        if (!mask.IsGray)
        {
            throw new InvalidDataException("Image XObject /SMask must be a single-component DeviceGray image.");
        }

        ApplySoftMask(surface, maskSurface);
    }

    /// <summary>
    ///     Multiplies the alpha channel of <paramref name="image"/>, in place, by the luminance
    ///     (red channel of the DeviceGray-decoded mask) of <paramref name="mask"/>, resampling the
    ///     mask to the image's dimensions with bilinear resampling when the sizes differ.
    /// </summary>
    private static void ApplySoftMask(Surface image, Surface mask)
    {
        // A mask of a different size is smoothly resampled (bilinear) to the image size first so
        // a low-resolution soft mask produces smooth edges rather than blocks
        var resized = mask.Width == image.Width && mask.Height == image.Height
            ? null
            : mask.Resize(image.Width, image.Height, ResamplingMode.Bilinear);
        using (resized)
        {
            var effective = resized ?? mask;
            for (var y = 0; y < image.Height; y++)
            {
                for (var x = 0; x < image.Width; x++)
                {
                    var pixel = image[x, y];
                    var opacity = effective[x, y].R;
                    image[x, y] = new Rgba32(pixel.R, pixel.G, pixel.B, (byte)(((pixel.A * opacity) + 127) / 255));
                }
            }
        }
    }

    /// <summary>
    ///     A decoded image-sample raster together with whether it is a single-component,
    ///     non-<c>/Indexed</c> (gray) image - the only kind valid as a soft-mask image.
    /// </summary>
    private readonly record struct DecodedImage(ImageRaster Raster, bool IsGray)
    {
        /// <summary>Gets the surface of an image decoded for the renderer (never for an export); the caller takes it over.</summary>
        internal Surface Surface => Raster.Surface;
    }

    /// <summary>
    ///     Decodes the sample data of an image XObject stream (everything
    ///     <see cref="DecodeImageXObject"/> documents except <c>/SMask</c> handling), applying the
    ///     stream's <c>/Decode</c> array to the samples for every encoding.
    /// </summary>
    /// <param name="stream">The image stream (an image XObject or a bridged inline image).</param>
    /// <param name="export">
    ///     <see langword="null"/> when the renderer paints the image; otherwise the settings and report of an export for
    ///     <c>PdfImageDecoder</c> (see <c>PdfDocument.ImageExport.cs</c>): sizes are checked against its limits, the
    ///     token is observed between stages, lossy conversions are reported, and masks are applied only when it says so.
    /// </param>
    private DecodedImage DecodeImageSamples(PdfObject stream, ImageExportContext? export = null)
    {
        var width = RequireIntEntry(stream, "Width");
        var height = RequireIntEntry(stream, "Height");
        ValidateImageDimensions(width, height, enforceSurfaceLimit: export is null);

        var (filterNames, filterParms) = ResolveFilterPipeline(stream);
        var special = TryDecodeSpecialFilterImage(stream, filterNames, filterParms, height, export);
        if (special is not null)
        {
            return special.Value;
        }

        var decoded = GetStreamDecodedBytes(stream);
        export?.ThrowIfCancelled();

        var colorSpaceObject = stream.Get("ColorSpace")
            ?? throw new InvalidDataException("Image XObject is missing required /ColorSpace.");
        var colorSpace = ResolveColorSpaceValue(Resolve(colorSpaceObject));

        var bitsPerComponent = RequireIntEntry(stream, "BitsPerComponent");
        if (bitsPerComponent is not (1 or 2 or 4 or 8 or 16))
        {
            throw new UnsupportedImageFeatureException(
                $"pdf-image-bitdepth-{bitsPerComponent}",
                $"Image XObjects with {bitsPerComponent}-bit components are not supported; only 1, 2, 4, 8 and 16 are supported.");
        }

        export?.ObserveBitDepth(bitsPerComponent);
        export?.ObserveColorSpace(colorSpace);
        var componentCount = ComponentCount(colorSpace);
        var indexed = colorSpace.Kind == PdfColorSpace.Family.Indexed;
        RejectExplicitLabDecode(stream, colorSpace);
        if (indexed && bitsPerComponent == 16)
        {
            throw new UnsupportedImageFeatureException(
                "pdf-image-bitdepth-16",
                "An /Indexed image with 16-bit indices is not supported.");
        }

        // Normalize every depth to one byte per component (non-indexed samples scaled to 0-255,
        // /Indexed samples kept as raw palette indices) so /Decode and color conversion share one path.
        var samples = UnpackSamples(decoded, width, height, componentCount, bitsPerComponent, indexed);
        export?.ThrowIfCancelled();
        var decodeRanges = ResolveDecodeArray(stream, componentCount, indexed, bitsPerComponent);
        if (decodeRanges is not null)
        {
            if (bitsPerComponent == 8)
            {
                // UnpackSamples returns the (possibly cached) decoded stream bytes for 8-bit data;
                // every other depth already produced a private buffer that can be modified in place.
                samples = (byte[])samples.Clone();
            }

            ApplyDecodeArray(samples, componentCount, decodeRanges, indexed, (1 << bitsPerComponent) - 1);
        }

        var raster = ConvertSamplesToRaster(colorSpace, samples, width, height, componentCount, large: export is not null);

        // An explicit /SMask takes precedence over a /Mask color-key array (ISO 32000-1 8.9.6.3)
        var colorKey = stream.Get("SMask") is null && (export?.ApplyMasks ?? true) ? ResolveColorKeyMask(stream, componentCount) : null;
        if (export is null && colorKey is null && stream.Get("SMask") is null && stream.Get("Mask") is { } maskEntry
            && Resolve(maskEntry).Kind != PdfKind.Stream)
        {
            // An unusable /Mask (not a color-key array of the right shape, and not a stencil stream) is left out of the
            // render, and the omission is noted; a stencil stream is a documented unsupported feature of rendering
            RecordMalformed("image-mask", "an image's /Mask was ignored and the image was painted without it", "/Mask is not a usable color-key array");
        }
        if (colorKey is not null)
        {
            ApplyColorKeyMask(raster, decoded, width, height, componentCount, bitsPerComponent, colorKey);
        }

        return new DecodedImage(raster, colorSpace.Kind == PdfColorSpace.Family.DeviceGray);
    }

    /// <summary>
    ///     Resolves an image's <c>/Mask</c> color-key array (ISO 32000-1 8.9.6.4) into
    ///     <c>2 x components</c> inclusive <c>[min, max]</c> pairs in raw sample units.
    /// </summary>
    /// <returns>
    ///     The ranges, or <see langword="null"/> when <c>/Mask</c> is absent, is not an array (a
    ///     stencil-mask stream is not supported), has a length other than
    ///     <c>2 x components</c>, or contains a non-number, a non-finite number, or a non-integral
    ///     number (sample values are integers): a malformed color key is ignored
    ///     (the image renders unmasked) rather than rejected.
    /// </returns>
    private int[]? ResolveColorKeyMask(PdfObject stream, int componentCount)
    {
        var entry = stream.Get("Mask");
        if (entry is null)
        {
            return null;
        }

        var mask = Resolve(entry);
        if (mask.Kind != PdfKind.Array || mask.Items.Count != 2 * componentCount)
        {
            return null;
        }

        var ranges = new int[2 * componentCount];
        for (var i = 0; i < ranges.Length; i++)
        {
            var item = Resolve(mask.Items[i]);
            if (item.Kind != PdfKind.Number)
            {
                return null;
            }

            // A color key is a list of integer sample values: a fractional or non-finite entry makes the
            // whole array malformed rather than being silently truncated into a different range.
            if (!double.IsFinite(item.Number) || !double.IsInteger(item.Number))
            {
                return null;
            }

            ranges[i] = (int)Math.Clamp(item.Number, int.MinValue, int.MaxValue);
        }

        return ranges;
    }

    /// <summary>
    ///     Makes every pixel of <paramref name="raster"/> fully transparent whose raw (undecoded,
    ///     unscaled) component values all lie within the inclusive <paramref name="ranges"/>
    ///     (color-key masking, ISO 32000-1 8.9.6.4). The comparison reads the raw bit-packed
    ///     samples of <paramref name="data"/> in the image's own <c>/BitsPerComponent</c> units,
    ///     before <c>/Decode</c> and color conversion.
    /// </summary>
    private static void ApplyColorKeyMask(
        ImageRaster raster, byte[] data, int width, int height, int componentCount, int bitsPerComponent, int[] ranges)
    {
        var rowBytes = (((long)width * componentCount * bitsPerComponent) + 7) / 8;
        var maxValue = (1 << bitsPerComponent) - 1;
        for (var y = 0; y < height; y++)
        {
            var rowStart = y * rowBytes;
            var pixels = raster.GetRowSpan(y);
            for (var x = 0; x < width; x++)
            {
                var masked = true;
                for (var c = 0; c < componentCount && masked; c++)
                {
                    var index = ((long)x * componentCount) + c;
                    int value;
                    if (bitsPerComponent == 16)
                    {
                        value = (data[rowStart + (2 * index)] << 8) | data[rowStart + (2 * index) + 1];
                    }
                    else
                    {
                        var bitOffset = index * bitsPerComponent;
                        var shift = 8 - bitsPerComponent - (int)(bitOffset & 7);
                        value = (data[rowStart + (bitOffset >> 3)] >> shift) & maxValue;
                    }

                    masked = value >= ranges[2 * c] && value <= ranges[(2 * c) + 1];
                }

                if (masked)
                {
                    pixels[x].A = 0;
                }
            }
        }
    }

    /// <summary>Validates an image XObject's <c>/Width</c> and <c>/Height</c>.</summary>
    /// <param name="width">The declared width.</param>
    /// <param name="height">The declared height.</param>
    /// <param name="enforceSurfaceLimit">
    ///     <see langword="true"/> for the renderer, which holds the image in a surface and so rejects a side beyond
    ///     <see cref="Surface.MaxDimension"/>; <see langword="false"/> for an export, which is bounded by its own limits.
    /// </param>
    /// <exception cref="InvalidDataException">Thrown when either is non-positive, or exceeds <see cref="Surface.MaxDimension"/> when that is enforced.</exception>
    private static void ValidateImageDimensions(int width, int height, bool enforceSurfaceLimit)
    {
        if (width <= 0 || height <= 0)
        {
            throw new InvalidDataException("Image XObject /Width and /Height must be positive integers.");
        }

        if (enforceSurfaceLimit && (width > Surface.MaxDimension || height > Surface.MaxDimension))
        {
            throw new InvalidDataException(
                $"Image XObject dimensions {width}x{height} exceed the maximum supported size of " +
                $"{Surface.MaxDimension}x{Surface.MaxDimension}.");
        }
    }

    /// <summary>
    ///     Decodes an image whose sole filter is DCT, JPX, CCITT fax or JBIG2 (each with its own
    ///     decoder), rejecting those filters when combined with others; returns
    ///     <see langword="null"/> for any other pipeline.
    /// </summary>
    /// <exception cref="InvalidDataException">Thrown when one of these filters is combined with another.</exception>
    private DecodedImage? TryDecodeSpecialFilterImage(
        PdfObject stream,
        IReadOnlyList<string> filterNames,
        IReadOnlyList<PdfObject?> filterParms,
        int height,
        ImageExportContext? export)
    {
        if (filterNames.Count == 1 && filterNames[0] == "DCTDecode")
        {
            return DecodeDctImageXObject(stream, filterParms[0], export);
        }

        if (filterNames.Contains("DCTDecode"))
        {
            throw new InvalidDataException("DCTDecode combined with another filter is not supported.");
        }

        if (filterNames.Count == 1 && filterNames[0] == "JPXDecode")
        {
            return DecodeJpxImageXObject(stream, export);
        }

        if (filterNames.Contains("JPXDecode"))
        {
            throw new InvalidDataException("JPXDecode combined with another filter is not supported.");
        }

        if (filterNames.Count == 1 && filterNames[0] == "CCITTFaxDecode")
        {
            return DecodeCcittFaxImageXObject(stream, filterParms[0], height, export);
        }

        if (filterNames.Contains("CCITTFaxDecode"))
        {
            throw new InvalidDataException("CCITTFaxDecode combined with another filter is not supported.");
        }

        if (filterNames.Count == 1 && filterNames[0] == "JBIG2Decode")
        {
            return DecodeJbig2ImageXObject(stream, filterParms[0], export);
        }

        if (filterNames.Contains("JBIG2Decode"))
        {
            throw new InvalidDataException("JBIG2Decode combined with another filter is not supported.");
        }

        // PdfKit decodes every general-purpose filter, so a filter still listed here is an image codec this
        // class has no decoder for: fail closed rather than read its data as raw samples.
        if (filterNames.Count > 0)
        {
            throw new UnsupportedImageFeatureException(
                $"pdf-filter-{filterNames[0]}",
                $"Stream filter '{filterNames[0]}' is not supported.");
        }

        return null;
    }

    /// <summary>Decodes a <c>/DCTDecode</c>-filtered image, applying its <c>/Decode</c> array.</summary>
    /// <param name="stream">The image stream.</param>
    /// <param name="filterParm">The <c>/DecodeParms</c> entry of the <c>DCTDecode</c> filter, or <see langword="null"/>.</param>
    /// <param name="export">
    ///     <see langword="null"/> when the renderer paints the image (a gray or RGB JPEG's own samples are used as they
    ///     are decoded, whatever <c>/ColorSpace</c> says; a CMYK JPEG is converted through it); otherwise the export
    ///     settings, which additionally check the JPEG's size and encoding, route every JPEG through <c>/ColorSpace</c>
    ///     and apply a <c>/Mask</c> color key.
    /// </param>
    private DecodedImage DecodeDctImageXObject(PdfObject stream, PdfObject? filterParm, ImageExportContext? export)
    {
        var rawBytes = GetStreamRawBytes(stream);
        if (export is not null)
        {
            CheckJpegForExport(rawBytes, export);
        }

        using var infoStream = new MemoryStream(rawBytes);
        var channels = JpegCodec.GetInfo(infoStream).Channels;
        var decodeRanges = ResolveDecodeArray(stream, channels, indexed: false);

        // The color transform is decided by (in order): the Adobe APP14 marker's transform byte, which wins over the
        // /ColorTransform decode parameter (ISO 32000-1, Table 8); the /ColorTransform parameter when the JPEG has no marker
        // (0 leaves the components as stored, RGB or CMYK; anything else transforms them, YCbCr to RGB or YCCK to CMYK);
        // then the default (YCbCr for three components unless identified R, G, B; none for four). CMYK samples stay as
        // stored (an Adobe JPEG stores them inverted): the image's /Decode array, as PDF producers write it, inverts them.
        var requestedTransform = filterParm is null ? -1 : GetIntEntry(filterParm, "ColorTransform", -1);
        // The renderer holds the JPEG in a surface and so keeps the surface's size ceiling; an export has checked the size
        // against its own limits (CheckJpegForExport) and is not bound by the surface
        var jpeg = JpegCodec.DecodeComponents(
            rawBytes, requestedTransform >= 0 ? requestedTransform : null, enforceMaxDimension: export is null);
        export?.ThrowIfCancelled();

        var raster = FinishDctSamples(jpeg, stream, decodeRanges, export);
        return new DecodedImage(raster, channels == 1);
    }

    /// <summary>
    ///     Turns the decoded component samples of a <c>DCTDecode</c> image into a raster: applies the <c>/Decode</c>
    ///     array and, for a CMYK JPEG (and always for an export), the image's color space; an export also applies a
    ///     <c>/Mask</c> color key and reports what it converted. A gray or RGB JPEG painted by the renderer keeps its own
    ///     samples, whatever <c>/ColorSpace</c> says.
    /// </summary>
    /// <param name="jpeg">The decoded samples (consumed: <c>/Decode</c> is applied to them in place).</param>
    /// <param name="stream">The image stream.</param>
    /// <param name="decodeRanges">The resolved <c>/Decode</c> ranges, or <see langword="null"/>.</param>
    /// <param name="export"><see langword="null"/> when the renderer paints the image; otherwise the settings and report of the export.</param>
    /// <returns>The raster (surface-backed for the renderer); the caller owns it.</returns>
    private ImageRaster FinishDctSamples(JpegComponentImage jpeg, PdfObject stream, double[]? decodeRanges, ImageExportContext? export)
    {
        var channels = jpeg.ComponentCount;
        var samples = jpeg.Samples;
        var colorKey = export is not null && stream.Get("SMask") is null && export.ApplyMasks ? ResolveColorKeyMask(stream, channels) : null;
        var keyed = colorKey is null ? null : KeyedPixels(samples, channels, colorKey);
        if (decodeRanges is not null)
        {
            ApplyDecodeArray(samples, channels, decodeRanges, indexed: false);
        }

        var deviceSpace = channels switch
        {
            1 => PdfColorSpace.DeviceGray,
            3 => PdfColorSpace.DeviceRGB,
            _ => PdfColorSpace.DeviceCMYK,
        };
        var colorSpace = deviceSpace;
        if (export is not null || channels == 4)
        {
            var colorSpaceEntry = stream.Get("ColorSpace");
            colorSpace = colorSpaceEntry is null ? deviceSpace : ResolveColorSpaceValue(Resolve(colorSpaceEntry));
            if (colorSpace.Kind == PdfColorSpace.Family.Pattern || ComponentCount(colorSpace) != channels)
            {
                export?.Add("jpeg-colorspace-ignored", "The JPEG's own components were used because they do not match /ColorSpace");
                colorSpace = deviceSpace;
            }
        }

        ImageRaster result;
        if (colorSpace.Kind is PdfColorSpace.Family.DeviceGray or PdfColorSpace.Family.DeviceRGB)
        {
            result = ImageRaster.Create(jpeg.Width, jpeg.Height, large: export is not null);
            try
            {
                SamplesToRaster(result, samples, channels);
            }
            catch
            {
                result.Dispose();
                throw;
            }
        }
        else
        {
            RejectExplicitLabDecode(stream, colorSpace);
            result = ConvertSamplesToRaster(colorSpace, samples, jpeg.Width, jpeg.Height, channels, large: export is not null);
        }

        export?.ObserveColorSpace(colorSpace);
        if (keyed is not null)
        {
            ApplyKeyedTransparency(result, keyed);
        }

        return result;
    }

    /// <summary>
    ///     Makes the pixels flagged in <paramref name="keyed"/> fully transparent (a <c>/Mask</c> color key); releases
    ///     <paramref name="raster"/> if that fails, because the caller never receives it in that case.
    /// </summary>
    private static void ApplyKeyedTransparency(ImageRaster raster, bool[] keyed)
    {
        try
        {
            for (var y = 0; y < raster.Height; y++)
            {
                var pixels = raster.GetRowSpan(y);
                var rowStart = (long)y * raster.Width;
                for (var x = 0; x < pixels.Length; x++)
                {
                    if (keyed[rowStart + x])
                    {
                        pixels[x].A = 0;
                    }
                }
            }
        }
        catch
        {
            raster.Dispose();
            throw;
        }
    }

    /// <summary>
    ///     Checks what an export needs to know before it decodes a JPEG: that its frame header is readable, that its size is
    ///     within the limits, and that it is an encoding the core JPEG codec decodes.
    /// </summary>
    /// <exception cref="InvalidDataException">The JPEG has no readable frame header.</exception>
    /// <exception cref="PdfImageTooLargeException">The JPEG's pixel count exceeds the limits.</exception>
    /// <exception cref="UnsupportedImageFeatureException">
    ///     The JPEG is not baseline or progressive 8-bit Huffman DCT (12-bit, arithmetic, lossless, hierarchical:
    ///     feature <c>pdf-jpeg-encoding</c>).
    /// </exception>
    private static void CheckJpegForExport(byte[] rawBytes, ImageExportContext export)
    {
        var header = PdfJpegHeader.Read(rawBytes) ?? throw new InvalidDataException("The JPEG data has no readable frame header.");
        export.CheckSize(header.Width, header.Height);
        if (!header.IsCommonEncoding)
        {
            throw new UnsupportedImageFeatureException(
                "pdf-jpeg-encoding", "Only baseline and progressive 8-bit Huffman JPEG data is supported.");
        }
    }

    /// <summary>Converts normalized one-byte-per-component samples to a color raster.</summary>
    /// <param name="colorSpace">The color space of the samples.</param>
    /// <param name="samples">The samples, one byte per component, row-major.</param>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    /// <param name="componentCount">The number of components per pixel.</param>
    /// <param name="large"><see langword="true"/> for an array-backed raster with no per-side limit (an export), <see langword="false"/> for a surface.</param>
    private static ImageRaster ConvertSamplesToRaster(
        PdfColorSpace colorSpace,
        byte[] samples,
        int width,
        int height,
        int componentCount,
        bool large)
    {
        var rowBytes = componentCount * width;

        // A 1-component image only has 256 possible sample values: convert each once (exact), so
        // calibrated/gamma spaces are not recomputed per pixel. Multi-component CIE-based images
        // memoize the previous pixel, since neighboring samples are frequently identical.
        var lut = componentCount == 1 ? BuildSampleLookup(colorSpace) : null;
        var memoizing = componentCount > 1
            && colorSpace.Kind is PdfColorSpace.Family.CalRGB or PdfColorSpace.Family.Lab;

        // A multi-component DeviceN image evaluates a tint-transform function per distinct pixel:
        // bound the work with a memo cache and a per-image evaluation budget (fail closed).
        var tintConverter = componentCount > 1 && colorSpace.Kind == PdfColorSpace.Family.DeviceN
            ? new TintImageConverter(colorSpace, MaxTintImageEvaluationCost)
            : null;
        var previousOffset = -1;
        var previousColor = default(Rgba32);

        // The raster is allocated only after the cheap setup above and is released if the
        // conversion loop fails (truncated samples, tint-budget exhaustion), because the caller
        // never receives it in that case
        var raster = ImageRaster.Create(width, height, large);
        try
        {
            for (var y = 0; y < height; y++)
            {
                var rowOffset = y * rowBytes;
                var pixels = raster.GetRowSpan(y);
                for (var x = 0; x < width; x++)
                {
                    var pixelOffset = rowOffset + (x * componentCount);
                    if (lut is not null)
                    {
                        if (pixelOffset >= samples.Length)
                        {
                            throw CreateSampleDataTruncatedException();
                        }

                        pixels[x] = lut[samples[pixelOffset]];
                        continue;
                    }

                    if (tintConverter is not null)
                    {
                        pixels[x] = tintConverter.Convert(samples, pixelOffset);
                        continue;
                    }

                    if (memoizing && previousOffset >= 0 && pixelOffset + componentCount <= samples.Length
                        && samples.AsSpan(pixelOffset, componentCount).SequenceEqual(samples.AsSpan(previousOffset, componentCount)))
                    {
                        pixels[x] = previousColor;
                        continue;
                    }

                    var color = SamplesToColor(colorSpace, samples, pixelOffset, componentCount);
                    pixels[x] = color;
                    previousOffset = pixelOffset;
                    previousColor = color;
                }
            }

            return raster;
        }
        catch
        {
            raster.Dispose();
            throw;
        }
    }

    /// <summary>
    ///     The per-image budget for uncached tint-transform evaluations of a multi-component
    ///     <c>/DeviceN</c> image, in estimated function-cost units (see
    ///     <see cref="IPdfMultiFunction.EstimatedCost"/>); exceeding it fails closed with feature
    ///     <c>pdf-image-tint-budget</c>.
    /// </summary>
    internal const long MaxTintImageEvaluationCost = 1L << 30;

    /// <summary>The maximum number of distinct sample tuples memoized per image by <see cref="TintImageConverter"/>.</summary>
    internal const int MaxTintImageCacheEntries = 1 << 16;

    /// <summary>
    ///     Converts the pixels of a multi-component <c>/DeviceN</c> image through its tint transform,
    ///     memoizing results by the raw sample tuple in a bounded cache and charging every uncached
    ///     evaluation against a work budget.
    /// </summary>
    internal sealed class TintImageConverter(PdfColorSpace colorSpace, long budget)
    {
        private readonly Dictionary<(ulong, ulong, ulong, ulong), Rgba32> _cache = [];
        private readonly int _count = colorSpace.ColorantNames.Length;
        private readonly long _costPerEvaluation = Math.Max(1L, colorSpace.TintFunction?.EstimatedCost ?? 1L);
        private long _spent;

        /// <summary>The number of uncached tint-function evaluations performed so far.</summary>
        internal int EvaluationCount { get; private set; }

        /// <summary>The number of entries currently memoized.</summary>
        internal int CacheCount => _cache.Count;

        /// <summary>Converts the pixel whose component samples start at <paramref name="offset"/>.</summary>
        /// <exception cref="UnsupportedImageFeatureException">Thrown (feature <c>pdf-image-tint-budget</c>) when the evaluation budget is exceeded.</exception>
        internal Rgba32 Convert(byte[] samples, int offset) => Convert(samples, offset, useCache: true);

        /// <summary>Converts a pixel, optionally bypassing the memo cache (used to prove cache transparency).</summary>
        internal Rgba32 Convert(byte[] samples, int offset, bool useCache)
        {
            if (offset < 0 || offset + _count > samples.Length)
            {
                throw CreateSampleDataTruncatedException();
            }

            var key = default((ulong, ulong, ulong, ulong));
            if (useCache)
            {
                ulong a = 0, b = 0, c = 0, d = 0;
                for (var i = 0; i < _count; i++)
                {
                    var v = (ulong)samples[offset + i] << (8 * (i & 7));
                    switch (i >> 3)
                    {
                        case 0: a |= v; break;
                        case 1: b |= v; break;
                        case 2: c |= v; break;
                        default: d |= v; break;
                    }
                }

                key = (a, b, c, d);
                if (_cache.TryGetValue(key, out var hit))
                {
                    return hit;
                }
            }

            _spent += _costPerEvaluation;
            if (_spent > budget)
            {
                throw new UnsupportedImageFeatureException(
                    "pdf-image-tint-budget",
                    "A /DeviceN image requires more tint-transform work than the per-image budget allows.");
            }

            EvaluationCount++;
            var color = SamplesToColor(colorSpace, samples, offset, _count);
            if (useCache && _cache.Count < MaxTintImageCacheEntries)
            {
                _cache[key] = color;
            }

            return color;
        }
    }

    /// <summary>
    ///     Builds the exact 256-entry sample-to-color table of a single-component color space.
    /// </summary>
    private static Rgba32[] BuildSampleLookup(PdfColorSpace colorSpace)
    {
        var table = new Rgba32[256];
        var one = new byte[1];
        for (var i = 0; i < table.Length; i++)
        {
            one[0] = (byte)i;
            table[i] = SamplesToColor(colorSpace, one, 0, 1);
        }

        return table;
    }

    /// <summary>The decoder limits for JPX images the renderer paints: the renderer's maximum image dimensions.</summary>
    private static readonly Jpeg2000DecoderLimits JpxDecoderLimits = new()
    {
        MaxWidth = Surface.MaxDimension,
        MaxHeight = Surface.MaxDimension,
    };

    /// <summary>
    ///     Builds the decoder limits for a JPX image of an export: no per-side limit (the codestream's size is checked
    ///     against the export's pixel limit from its header before decoding), and sample budgets that follow that pixel
    ///     limit, so an image the caller allows is not refused by the codec's smaller defaults.
    /// </summary>
    /// <param name="export">The export settings.</param>
    /// <returns>The limits.</returns>
    private static Jpeg2000DecoderLimits ExportJpxDecoderLimits(ImageExportContext export)
    {
        var defaults = Jpeg2000DecoderLimits.Default;

        // Four samples per pixel at most (CMYK) plus the codec's own bookkeeping bound the planes it may hold
        var samples = (int)Math.Min(int.MaxValue, Math.Max(defaults.MaxTotalSamples, Math.Min(export.MaxPixels, ImageRaster.MaxLargePixels) * 4));
        return new Jpeg2000DecoderLimits
        {
            MaxWidth = int.MaxValue,
            MaxHeight = int.MaxValue,
            MaxTotalSamples = samples,
            MaxTileSamples = Math.Max(defaults.MaxTileSamples, samples),
        };
    }

    /// <summary>
    ///     Decodes a bare <c>/Filter /JPXDecode</c> image XObject (JPEG 2000) via
    ///     <see cref="Jpeg2000Codec.Decode(byte[])"/>, trusting the decoded dimensions over
    ///     <c>/Width</c>/<c>/Height</c> like <c>DCTDecode</c>.
    /// </summary>
    /// <remarks>
    ///     When <c>/ColorSpace</c> is absent the JPEG 2000 data's own color space (gray, sRGB/sYCC,
    ///     CMYK, or by channel count) is used; when present it overrides it (device spaces,
    ///     <c>/ICCBased</c> by component count, and <c>/Indexed</c>, where the sample is the raw
    ///     palette index - which requires 8-bit index data, since samples are scaled to 8 bits)
    ///     and its component count must equal the decoded color channel count. An overriding
    ///     <c>/ColorSpace</c> is rejected when the JP2 data has its own palette (the decoder has
    ///     already expanded it), and an <c>/Indexed</c> one when the samples are not 8-bit. An optional
    ///     <c>/Decode</c> array maps each 8-bit sample linearly. <c>/SMaskInData</c> <c>1</c> uses
    ///     the codestream's opacity channel as alpha, <c>2</c> additionally un-premultiplies the
    ///     component samples (before <c>/Decode</c> and the color conversion; rejected for
    ///     <c>/Indexed</c>); both are ignored when the image has an explicit <c>/SMask</c>. The decode of a rendered
    ///     image is bounded by the renderer-wide maximum image dimension (<c>Surface.MaxDimension</c>) through
    ///     <see cref="Jpeg2000DecoderLimits"/>, so an oversized codestream is rejected before allocation; an export
    ///     has no per-side limit and bounds the codestream by its pixel limit (see <see cref="ExportJpxDecoderLimits"/>).
    ///     The dictionary's <c>/Width</c> and <c>/Height</c> are not used as limits.
    /// </remarks>
    /// <exception cref="InvalidDataException">
    ///     Thrown for malformed JPEG 2000 data, an invalid <c>/Decode</c> or <c>/SMaskInData</c>,
    ///     or a <c>/ColorSpace</c> whose component count disagrees with the decoded data.
    /// </exception>
    /// <exception cref="UnsupportedImageFeatureException">
    ///     Thrown for JPEG 2000 features the decoder does not support, an unsupported <c>/ColorSpace</c>,
    ///     a <c>/ColorSpace</c> override on palette-mapped JP2 data, or an <c>/Indexed</c> space over non-8-bit samples.
    /// </exception>
    private DecodedImage DecodeJpxImageXObject(PdfObject stream, ImageExportContext? export)
    {
        var smaskInData = GetIntEntry(stream, "SMaskInData", 0);
        if (smaskInData is < 0 or > 2)
        {
            throw new InvalidDataException("Image XObject /SMaskInData must be 0, 1, or 2.");
        }

        // Bound the decode explicitly by the renderer's own maximum image size: the codec checks
        // the limits while parsing the header, before allocating any plane. The PDF /Width and
        // /Height are deliberately not used as the limit - like DCTDecode, the decoder's own
        // dimensions are trusted over a mismatching dictionary.
        // An export enforces its pixel limit from the codestream header (the same SIZ marker the decoder reads)
        // before the decoder allocates any plane, so a small custom limit bounds the work of a large image
        var jpxBytes = GetStreamRawBytes(stream);
        if (export is not null)
        {
            using var headerStream = new MemoryStream(jpxBytes);
            var header = Jpeg2000Codec.GetInfo(headerStream);
            export.CheckSize(header.Width, header.Height);
        }

        var jp2 = Jpeg2000Codec.Decode(jpxBytes, export is null ? JpxDecoderLimits : ExportJpxDecoderLimits(export));
        if (export is not null)
        {
            export.CheckSize(jp2.Width, jp2.Height);
            export.ThrowIfCancelled();
            export.ObserveBitDepth(jp2.BitDepth);
        }

        var colorSpaceObject = stream.Get("ColorSpace");
        var colorSpace = ResolveJpxColorSpace(colorSpaceObject, jp2);
        export?.ObserveColorSpace(colorSpace);

        var componentCount = ComponentCount(colorSpace);
        if (componentCount != jp2.ColorChannelCount)
        {
            throw new InvalidDataException(
                $"JPXDecode image has {jp2.ColorChannelCount} color channels but /ColorSpace has {componentCount} components.");
        }

        if (export is not null)
        {
            NoteUnappliedColorKey(stream, colorSpace, export);
        }

        var indexed = colorSpace.Kind == PdfColorSpace.Family.Indexed;
        RejectExplicitLabDecode(stream, colorSpace);
        var samples = jp2.ColorSamples;
        var useAlpha = smaskInData != 0 && jp2.AlphaSamples is not null && stream.Get("SMask") is null
            && (export?.ApplyMasks ?? true);
        if (useAlpha && smaskInData == 2)
        {
            // /SMaskInData 2 means the color samples are premultiplied by opacity: undo that on
            // the component samples, before /Decode and the color-space conversion, because the
            // conversion (notably CMYK -> RGB) is not linear in the premultiplied values.
            if (indexed)
            {
                throw new UnsupportedImageFeatureException(
                    "pdf-jpx-smaskindata-indexed",
                    "JPXDecode images with an /Indexed /ColorSpace cannot use /SMaskInData 2 (premultiplied indices).");
            }

            samples = UnpremultiplySamples(samples, jp2.AlphaSamples!, componentCount);
        }

        var decodeRanges = ResolveDecodeArray(stream, componentCount, indexed);
        if (decodeRanges is not null)
        {
            // samples is either the codec result (owned by this call) or an unpremultiplied copy.
            ApplyDecodeArray(samples, componentCount, decodeRanges, indexed);
        }

        // Release the raster if the per-pixel conversion fails (for example truncated samples),
        // because the caller never receives it in that case
        var raster = ImageRaster.Create(jp2.Width, jp2.Height, large: export is not null);
        try
        {
            for (var y = 0; y < jp2.Height; y++)
            {
                var pixels = raster.GetRowSpan(y);
                var rowStart = (long)y * jp2.Width;
                for (var x = 0; x < pixels.Length; x++)
                {
                    var i = (int)(rowStart + x);
                    var color = SamplesToColor(colorSpace, samples, i * componentCount, componentCount);
                    if (useAlpha)
                    {
                        color.A = jp2.AlphaSamples![i];
                    }

                    pixels[x] = color;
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
    ///     Resolves the color space of a JPX image: the codestream's own (or channel-count-implied)
    ///     device space when <paramref name="colorSpaceObject"/> is <see langword="null"/>, otherwise
    ///     the PDF override, validated against the JP2 data.
    /// </summary>
    /// <exception cref="InvalidDataException">Thrown when an override is <c>/Pattern</c>.</exception>
    /// <exception cref="UnsupportedImageFeatureException">
    ///     Thrown for an undeterminable color space, an override on palette data, or an
    ///     <c>/Indexed</c> space over non-8-bit samples.
    /// </exception>
    private PdfColorSpace ResolveJpxColorSpace(PdfObject? colorSpaceObject, Jpeg2000Image jp2)
    {
        if (colorSpaceObject is null)
        {
            return DeriveJpxColorSpace(jp2);
        }

        var colorSpace = ResolveColorSpaceValue(Resolve(colorSpaceObject));
        if (colorSpace.Kind == PdfColorSpace.Family.Pattern)
        {
            throw new InvalidDataException("Image XObject /ColorSpace must not be /Pattern.");
        }

        if (jp2.HasPalette)
        {
            throw new UnsupportedImageFeatureException(
                "pdf-jpx-palette-colorspace",
                "JPXDecode images whose JP2 data has a palette cannot be combined with a PDF /ColorSpace override.");
        }

        if (colorSpace.Kind == PdfColorSpace.Family.Indexed && jp2.BitDepth != 8)
        {
            throw new UnsupportedImageFeatureException(
                "pdf-jpx-indexed-bit-depth",
                $"JPXDecode images with an /Indexed /ColorSpace require 8-bit samples, not {jp2.BitDepth}-bit.");
        }

        return colorSpace;
    }

    /// <summary>Derives a device color space from the JP2 data's own color space or channel count.</summary>
    private static PdfColorSpace DeriveJpxColorSpace(Jpeg2000Image jp2) =>
        jp2.ColorSpace switch
        {
            Jpeg2000ColorSpace.Gray => PdfColorSpace.DeviceGray,
            Jpeg2000ColorSpace.Srgb => PdfColorSpace.DeviceRGB,
            Jpeg2000ColorSpace.Cmyk => PdfColorSpace.DeviceCMYK,
            _ => jp2.ColorChannelCount switch
            {
                1 => PdfColorSpace.DeviceGray,
                3 => PdfColorSpace.DeviceRGB,
                4 => PdfColorSpace.DeviceCMYK,
                _ => throw new UnsupportedImageFeatureException(
                    "pdf-jpx-colorspace",
                    $"JPXDecode images with {jp2.ColorChannelCount} color channels need an explicit /ColorSpace."),
            },
        };

    /// <summary>
    ///     Divides each interleaved 8-bit component sample by its pixel's opacity
    ///     (<c>v' = min(255, v * 255 / alpha)</c>), undoing premultiplication; fully transparent
    ///     pixels (alpha <c>0</c>) are left unchanged.
    /// </summary>
    private static byte[] UnpremultiplySamples(byte[] samples, byte[] alpha, int componentCount)
    {
        var result = new byte[samples.Length];
        for (var i = 0; i < samples.Length; i++)
        {
            var a = alpha[i / componentCount];
            result[i] = a == 0 ? samples[i] : (byte)Math.Min(255, ((samples[i] * 255) + (a / 2)) / a);
        }

        return result;
    }

    /// <summary>
    ///     Resolves and validates an image <c>/Decode</c> array into <c>2 x components</c> numbers
    ///     (<c>Dmin</c>, <c>Dmax</c> per component), shared by every image encoding.
    /// </summary>
    /// <returns>
    ///     The ranges, or <see langword="null"/> when <c>/Decode</c> is absent or is the identity
    ///     mapping (<c>[0 1]</c> per component, or <c>[0 255]</c> for an <c>/Indexed</c> space).
    /// </returns>
    /// <exception cref="InvalidDataException">Thrown when the array is not <c>2 x components</c> numbers.</exception>
    private double[]? ResolveDecodeArray(PdfObject stream, int componentCount, bool indexed, int bitsPerComponent = 8)
    {
        var entry = stream.Get("Decode");
        if (entry is null)
        {
            return null;
        }

        var decode = Resolve(entry);
        if (decode.Kind != PdfKind.Array || decode.Items.Count != 2 * componentCount)
        {
            throw new InvalidDataException($"Image XObject /Decode must be an array of {2 * componentCount} numbers.");
        }

        var ranges = new double[2 * componentCount];
        for (var i = 0; i < ranges.Length; i++)
        {
            var item = Resolve(decode.Items[i]);
            if (item.Kind != PdfKind.Number)
            {
                throw new InvalidDataException("Image XObject /Decode must contain only numbers.");
            }

            ranges[i] = item.Number;
        }

        var identityMax = indexed ? (double)((1 << bitsPerComponent) - 1) : 1.0;
        var identity = true;
        for (var c = 0; c < componentCount; c++)
        {
            identity &= Math.Abs(ranges[2 * c]) < 1e-9 && Math.Abs(ranges[(2 * c) + 1] - identityMax) < 1e-9;
        }

        return identity ? null : ranges;
    }

    /// <summary>
    ///     Applies resolved <c>/Decode</c> ranges, in place, to interleaved 8-bit samples:
    ///     <c>v' = Dmin + (v / 255) * (Dmax - Dmin)</c> per component, re-quantized to 8 bits
    ///     (for a non-<c>/Indexed</c> space the decode range is <c>[0, 1]</c>-normalized; for
    ///     <c>/Indexed</c> it is in palette-index units).
    /// </summary>
    private static void ApplyDecodeArray(
        byte[] samples, int componentCount, double[] ranges, bool indexed, int indexedMaxSample = 255)
    {
        var maxSample = indexed ? indexedMaxSample : 255;
        for (var i = 0; i < samples.Length; i++)
        {
            var component = i % componentCount;
            var min = ranges[2 * component];
            var max = ranges[(2 * component) + 1];
            var value = min + (samples[i] / (double)maxSample * (max - min));
            var scaled = indexed ? value : value * 255.0;
            samples[i] = (byte)Math.Clamp((int)Math.Round(scaled), 0, 255);
        }
    }

    /// <summary>
    ///     Writes interleaved one-byte gray (<paramref name="channels"/> <c>1</c>) or RGB (<c>3</c>) samples into
    ///     <paramref name="raster"/> as opaque pixels.
    /// </summary>
    private static void SamplesToRaster(ImageRaster raster, byte[] samples, int channels)
    {
        var index = 0;
        for (var y = 0; y < raster.Height; y++)
        {
            var pixels = raster.GetRowSpan(y);
            for (var x = 0; x < pixels.Length; x++)
            {
                var r = samples[index++];
                if (channels == 3)
                {
                    var g = samples[index++];
                    var b = samples[index++];
                    pixels[x] = new Rgba32(r, g, b, 255);
                }
                else
                {
                    pixels[x] = new Rgba32(r, r, r, 255);
                }
            }
        }
    }

    /// <summary>
    ///     Unpacks raw image sample data of any supported <c>/BitsPerComponent</c> (1, 2, 4, 8 or
    ///     16; rows are padded to whole bytes) into one byte per component. Non-<c>/Indexed</c>
    ///     samples are scaled to the 0-255 range (16-bit samples keep their high byte);
    ///     <c>/Indexed</c> samples stay raw palette indices.
    /// </summary>
    /// <exception cref="InvalidDataException">Thrown when <paramref name="data"/> is shorter than the image needs.</exception>
    private static byte[] UnpackSamples(
        byte[] data, int width, int height, int componentCount, int bitsPerComponent, bool indexed)
    {
        var perRow = (long)width * componentCount;
        var rowBytes = ((perRow * bitsPerComponent) + 7) / 8;
        if (data.Length < rowBytes * height)
        {
            throw CreateSampleDataTruncatedException();
        }

        if (bitsPerComponent == 8)
        {
            return data;
        }

        var maxValue = (1 << bitsPerComponent) - 1;
        var result = new byte[perRow * height];
        var o = 0;
        for (var y = 0; y < height; y++)
        {
            var rowStart = y * rowBytes;
            for (var i = 0L; i < perRow; i++)
            {
                if (bitsPerComponent == 16)
                {
                    result[o++] = data[rowStart + (2 * i)];
                    continue;
                }

                var bitOffset = i * bitsPerComponent;
                var shift = 8 - bitsPerComponent - (int)(bitOffset & 7);
                var value = (data[rowStart + (bitOffset >> 3)] >> shift) & maxValue;
                result[o++] = (byte)(indexed ? value : value * 255 / maxValue);
            }
        }

        return result;
    }

    /// <summary>
    ///     Decodes a bare <c>/Filter /CCITTFaxDecode</c> image XObject (<see cref="DecodeImageXObject"/>'s
    ///     own dedicated branch): resolves <c>/K</c>/<c>/Columns</c>/<c>/Rows</c>/<c>/BlackIs1</c>/
    ///     <c>/EncodedByteAlign</c>/<c>/EndOfLine</c> from <paramref name="parm"/> (the pipeline's
    ///     sole, possibly-<see langword="null"/> <c>/DecodeParms</c> entry) together with
    ///     <c>/DamagedRowsBeforeError</c>; an absent or <c>0</c> <c>/Rows</c> leaves the row count to the data, up to
    ///     <paramref name="imageHeight"/>. It then decodes via
    ///     <see cref="DecodeCcittFax"/> and composites the result through the shared
    ///     <c>/ColorSpace</c> pipeline (<see cref="SamplesToColor"/>), using <c>/Columns</c>/the
    ///     decoded row count - not <c>/Width</c>/<c>/Height</c> - as the authoritative surface
    ///     dimensions. Repaired damaged rows are reported (see <see cref="ReportDamagedCcittRows"/>).
    /// </summary>
    /// <exception cref="InvalidDataException">
    ///     Thrown when the resolved <c>/Columns</c> or <c>/Rows</c> is zero, negative, or (for the renderer) exceeds
    ///     <see cref="Surface.MaxDimension"/>, or propagated from <see cref="DecodeCcittFax"/> for
    ///     a malformed/truncated CCITT bit stream.
    /// </exception>
    /// <exception cref="UnsupportedImageFeatureException">
    ///     Thrown when the resolved <c>/ColorSpace</c> has more than 1 component.
    /// </exception>
    private DecodedImage DecodeCcittFaxImageXObject(PdfObject stream, PdfObject? parm, int imageHeight, ImageExportContext? export)
    {
        var rawBytes = GetStreamRawBytes(stream);
        var k = parm is null ? 0 : GetIntEntry(parm, "K", 0);
        var columns = parm is null ? 1728 : GetIntEntry(parm, "Columns", 1728);
        var rowsParam = parm is null ? 0 : GetIntEntry(parm, "Rows", 0);
        var damagedRowsBeforeError = parm is null ? 0 : Math.Max(0, GetIntEntry(parm, "DamagedRowsBeforeError", 0));

        // An absent /Rows leaves the row count to the data, but never beyond the image's own /Height
        var rows = rowsParam > 0 ? rowsParam : imageHeight;
        var options = new CcittOptions(
            k,
            columns,
            rowsParam > 0 ? rowsParam : 0,
            imageHeight,
            BlackIs1: parm is not null && GetBoolEntry(parm, "BlackIs1", false),
            EncodedByteAlign: parm is not null && GetBoolEntry(parm, "EncodedByteAlign", false),
            EndOfLine: parm is not null && GetBoolEntry(parm, "EndOfLine", false),
            EndOfBlock: parm is null || GetBoolEntry(parm, "EndOfBlock", true),
            damagedRowsBeforeError);

        // Reject oversized, zero, or negative /Columns or /Rows before decoding - DecodeCcittFax
        // allocates buffers sized directly by these attacker-controlled
        // values, so the bounds-check must run before that call (not merely before the later
        // raster allocation) to prevent a huge, zero-sized, or negative-sized internal
        // allocation from ever happening for a crafted image dictionary. The renderer holds the image in a surface and so
        // also rejects a side beyond the surface's ceiling; an export is bounded by its own limits (CheckSize) instead.
        if (columns <= 0 || rows <= 0
            || (export is null && (columns > Surface.MaxDimension || rows > Surface.MaxDimension)))
        {
            throw new InvalidDataException(
                $"CCITTFaxDecode image dimensions {columns}x{rows} are invalid or exceed the maximum supported " +
                $"size of {Surface.MaxDimension}x{Surface.MaxDimension}.");
        }

        export?.CheckSize(columns, rows);
        var ccitt = DecodeCcittFax(rawBytes, options);
        var decoded = ccitt.Samples;
        rows = ccitt.Rows;
        export?.ThrowIfCancelled();
        if (ccitt.DamagedRows > 0)
        {
            ReportDamagedCcittRows(ccitt.DamagedRows, export);
        }

        var colorSpaceObject = stream.Get("ColorSpace");
        var colorSpace = colorSpaceObject is null
            ? PdfColorSpace.DeviceGray
            : ResolveColorSpaceValue(Resolve(colorSpaceObject));

        var componentCount = ComponentCount(colorSpace);
        if (componentCount != 1)
        {
            throw new UnsupportedImageFeatureException(
                "pdf-ccittfax-colorspace",
                "CCITTFaxDecode images require a single-component /ColorSpace.");
        }

        if (export is not null)
        {
            export.ObserveColorSpace(colorSpace);
            NoteUnappliedColorKey(stream, colorSpace, export);
        }

        var indexed = colorSpace.Kind == PdfColorSpace.Family.Indexed;
        var decodeRanges = ResolveDecodeArray(stream, 1, indexed);
        if (decodeRanges is not null)
        {
            ApplyDecodeArray(decoded, 1, decodeRanges, indexed);
        }

        // Release the raster if the per-pixel conversion fails (for example an /Indexed palette
        // lookup error), because the caller never receives it in that case
        var raster = ImageRaster.Create(columns, rows, large: export is not null);
        try
        {
            for (var y = 0; y < rows; y++)
            {
                var rowOffset = y * columns;
                var pixels = raster.GetRowSpan(y);
                for (var x = 0; x < columns; x++)
                {
                    pixels[x] = SamplesToColor(colorSpace, decoded, rowOffset + x, 1);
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
    ///     Reports that damaged rows of a <c>CCITTFaxDecode</c> image were replaced by the row above them: as the
    ///     <c>ccitt-damaged-rows-repaired</c> conversion of an export, or as a note of the render otherwise.
    /// </summary>
    private void ReportDamagedCcittRows(int damagedRows, ImageExportContext? export)
    {
        var text = $"{damagedRows} damaged CCITT row(s) were replaced by the row above them";
        if (export is not null)
        {
            export.Add("ccitt-damaged-rows-repaired", text);
            return;
        }

        AddRenderNote(new PdfRenderNote("pdf-image-ccitt-damaged-rows-repaired", ImageSources.ImageDiagnosticSeverity.Warning, text));
    }

    /// <summary>
    ///     Converts <paramref name="count"/> consecutive raw 8-bit samples (each in <c>[0, 255]</c>)
    ///     starting at <paramref name="offset"/> into an opaque <see cref="Rgba32"/> color, reusing
    ///     <see cref="ColorFromComponents"/> so image decoding and the <c>rg</c>/<c>k</c>/<c>sc</c>
    ///     color operators share exactly the same color-space conversion formulas.
    /// </summary>
    private static Rgba32 SamplesToColor(PdfColorSpace colorSpace, byte[] decoded, int offset, int count)
    {
        if (offset < 0 || count < 0 || offset + count > decoded.Length)
        {
            throw CreateSampleDataTruncatedException();
        }

        if (colorSpace.Kind == PdfColorSpace.Family.Indexed)
        {
            // An /Indexed sample is a raw palette index, not a [0, 1]-normalized component - do
            // not divide by 255.0 like every other color space below.
            return IndexedToColor(colorSpace, decoded[offset]);
        }

        Span<double> components = count <= MaxStackColorComponents ? stackalloc double[count] : new double[count];
        for (var i = 0; i < count; i++)
        {
            components[i] = decoded[offset + i] / 255.0;
        }

        return ColorFromNormalizedSpan(colorSpace, components);
    }

    /// <summary>
    ///     Rejects an explicit <c>/Decode</c> array on a <c>Lab</c> image: <c>Lab</c>'s default
    ///     decode is <c>[0 100 amin amax bmin bmax]</c> rather than the identity, so an explicit
    ///     array would need conversion into the normalized-sample convention; that is not
    ///     implemented and fails closed instead of risking silently wrong colors.
    /// </summary>
    /// <exception cref="UnsupportedImageFeatureException">
    ///     Thrown (feature <c>pdf-image-lab-decode</c>) when <paramref name="colorSpace"/> is
    ///     <c>Lab</c> and <paramref name="stream"/> has a <c>/Decode</c> entry.
    /// </exception>
    private static void RejectExplicitLabDecode(PdfObject stream, PdfColorSpace colorSpace)
    {
        if (colorSpace.Kind == PdfColorSpace.Family.Lab && stream.Get("Decode") is not null)
        {
            throw new UnsupportedImageFeatureException(
                "pdf-image-lab-decode",
                "An explicit /Decode array on a /Lab image is not supported.");
        }
    }

    /// <summary>
    ///     Composites a decoded image onto the destination surface, mapping the image's unit
    ///     square (<c>[0, 1] x [0, 1]</c>) through <paramref name="ctm"/> onto device space and
    ///     sampling the source for every destination pixel in the transformed footprint's
    ///     device-space bounding box.
    /// </summary>
    /// <remarks>
    ///     An axis-aligned image (no rotation or skew) is resampled once per draw by
    ///     <c>SurfaceResampler</c> to exactly the device pixels it covers (area averaging when
    ///     shrunk, Catmull-Rom bicubic when enlarged, an exact copy at whole-pixel 1:1) and that
    ///     window is composited 1:1, so thin features such as one-pixel rules are attenuated rather
    ///     than dropped. A rotated or skewed image is prefiltered (box reduction when shrunk) and
    ///     inverse-mapped with bilinear sampling. A non-invertible (degenerate) <paramref name="ctm"/> silently paints
    ///     nothing, rather than throwing. Per the PDF specification's image-space convention,
    ///     image sample row <c>0</c> is the <em>top</em> of the unit square (the opposite of
    ///     user-space's y-up convention). The flip is folded into the pixel-to-device matrix handed
    ///     to <c>TryResampleToDevice</c>; the explicit <c>row = floor((1 - v) * image.Height)</c>
    ///     formula applies only to the rotated/skewed fallback. Each sampled
    ///     source pixel is alpha-blended "over" the existing destination pixel via
    ///     <see cref="Rgba32.CompositeOver"/> (standard Porter-Duff "over" compositing) rather
    ///     than overwriting it outright, so a source pixel with a non-opaque (including fully
    ///     transparent) alpha channel lets the existing destination content show through
    ///     correctly instead of being replaced by whatever RGB value happens to be stored
    ///     alongside that transparent alpha. When the current graphics state has an active
    ///     <see cref="GraphicsState.Clip"/> (PDF 32000-1 &#xA7;8.5.4), each sampled source pixel's
    ///     own alpha is first multiplied by that pixel's clip coverage - restricting image
    ///     painting to the current clipping path exactly like every <see cref="Drawing.PathFiller"/>
    ///     fill/stroke call site already does, since an image paint
    ///     bypasses <see cref="Drawing.PathFiller"/> entirely and must therefore enforce the clip
    ///     directly here instead. The graphics state itself is read via a null-conditional access
    ///     (<c>_gs?.Clip</c>, treating an absent graphics state identically to "no clip active")
    ///     purely so <c>PdfDocumentImageCompositingTests</c>'s reflection-based direct invocation
    ///     against an otherwise-uninitialized <see cref="PdfDocument"/> instance (which never runs
    ///     a render, and so never assigns <c>_gs</c>) keeps working -
    ///     every real render-driven call always has a non-null <c>_gs</c> by this point.
    /// </remarks>
    private void CompositeImageOntoSurface(Surface image, Matrix3x2 ctm)
    {
        if (!Matrix3x2.Invert(ctm, out var inverse))
        {
            return;
        }

        var pixelToDevice = Matrix3x2.CreateScale(1f / image.Width, -1f / image.Height) * Matrix3x2.CreateTranslation(0f, 1f) * ctm;

        // Axis-aligned placement (the overwhelmingly common case): resample once to the exact
        // device-pixel rectangle the image covers, then composite that window 1:1
        if (SurfaceResampler.TryResampleToDevice(image, pixelToDevice, _surface.Width, _surface.Height, ResamplingMode.Auto, out var window, out var origin))
        {
            using (window)
            {
                if (window is not null)
                {
                    var left = pixelToDevice.M31;
                    var right = left + (pixelToDevice.M11 * image.Width);
                    var top = pixelToDevice.M32;
                    var bottom = top + (pixelToDevice.M22 * image.Height);
                    CompositeWindow(
                        window, origin.X, origin.Y, (MathF.Min(left, right), MathF.Min(top, bottom), MathF.Max(left, right), MathF.Max(top, bottom)));
                }
            }

            return;
        }

        // Rotated or skewed placement: inverse-map each destination pixel and sample a
        // prefiltered source bilinearly
        var sampled = SurfaceResampler.Prefilter(image, pixelToDevice, out _, out var factorX, out var factorY);
        var reduced = !ReferenceEquals(sampled, image);
        using (reduced ? sampled : null)
        {
            CompositeSampledImage(sampled, image.Width, image.Height, factorX, factorY, ctm, inverse);
        }
    }

    /// <summary>
    ///     Composites a device-aligned resampled image window 1:1 at (<paramref name="originX"/>,
    ///     <paramref name="originY"/>), scaling each pixel's alpha by the current clip coverage.
    /// </summary>
    private void CompositeWindow(Surface window, int originX, int originY, (float Left, float Top, float Right, float Bottom) shape)
    {
        var clip = _gs?.Clip;

        // A rectangle or rectangle-union clip is evaluated geometrically against the device
        // rectangle of the image (coverage of image-and-clip divided by coverage of the image), so
        // an image edge coincident with a clip edge is counted once instead of being attenuated by
        // the edge-pixel coverage of the clip on top of it. Dense (curved) clips keep the
        // per-pixel product; rotated or skewed images never reach this method.
        var shapeRects = clip?.GetRectsWithinShape(shape);
        // One scratch buffer reused for every row (no per-row list or array allocation).
        var rowRectBuffer = shapeRects is null ? [] : new float[shapeRects.Length];
        for (var y = 0; y < window.Height; y++)
        {
            var dy = originY + y;
            var rowRectCount = GatherRowRects(shapeRects, rowRectBuffer, dy);
            var rowRectSpan = rowRectBuffer.AsSpan(0, rowRectCount);

            var rowShape = Drawing.ClipMask.AxisOverlap(dy, shape.Top, shape.Bottom);
            for (var x = 0; x < window.Width; x++)
            {
                var dx = originX + x;
                var clipCoverage = 1f;
                if (clip is not null)
                {
                    var shapeArea = Drawing.ClipMask.AxisOverlap(dx, shape.Left, shape.Right) * rowShape;
                    clipCoverage = shapeRects is not null && shapeArea > 1e-6f
                        ? Math.Min(1f, Drawing.ClipMask.RectsCoverage(rowRectSpan, dx, dy) / shapeArea)
                        : clip.GetCoverage(dx, dy);
                }

                if (clipCoverage <= 0f)
                {
                    continue;
                }

                // Round the same way Surface's own compositing pipeline does (AwayFromZero)
                var sourcePixel = ScaleAlpha(window[x, y], clipCoverage);

                _surface[dx, dy] = Rgba32.CompositeOver(_surface[dx, dy], sourcePixel);
            }
        }
    }

    /// <summary>Copies the rectangles overlapping device row <paramref name="dy"/> into <paramref name="rowRectBuffer"/>, returning the float count copied.</summary>
    private static int GatherRowRects(float[]? shapeRects, float[] rowRectBuffer, int dy)
    {
        var rowRectCount = 0;
        if (shapeRects is null)
        {
            return rowRectCount;
        }

        for (var i = 0; i < shapeRects.Length; i += 4)
        {
            if (shapeRects[i + 1] < dy + 1f && shapeRects[i + 3] > dy)
            {
                shapeRects.AsSpan(i, 4).CopyTo(rowRectBuffer.AsSpan(rowRectCount));
                rowRectCount += 4;
            }
        }

        return rowRectCount;
    }

    /// <summary>Scales the pixel alpha by <paramref name="coverage"/> when below 1, rounding AwayFromZero like Surface compositing.</summary>
    private static Rgba32 ScaleAlpha(Rgba32 pixel, float coverage)
    {
        if (coverage >= 1f)
        {
            return pixel;
        }

        return new Rgba32(
            pixel.R, pixel.G, pixel.B,
            (byte)Math.Round(pixel.A * coverage, MidpointRounding.AwayFromZero));
    }

    /// <summary>Message for a truncated image sample stream.</summary>
    private const string SampleDataTruncatedMessage = "Image XObject sample data is truncated.";

    /// <summary>The stable code (<c>Data["Code"]</c>) of the failure of an image whose sample data is shorter than its size needs.</summary>
    internal const string SampleDataTruncatedCode = "pdf-sample-data-truncated";

    /// <summary>
    ///     Creates the exception for an image whose sample data is shorter than its size needs: an
    ///     <see cref="InvalidDataException"/> whose <see cref="Exception.Data"/> entry <c>"Code"</c> is
    ///     <see cref="SampleDataTruncatedCode"/>, so <see cref="PdfImageDecoder"/> can look for a more accurate cause of the
    ///     short data (a corrupt compressed stream) without parsing the message.
    /// </summary>
    /// <returns>The exception to throw.</returns>
    private static InvalidDataException CreateSampleDataTruncatedException()
    {
        var exception = new InvalidDataException(SampleDataTruncatedMessage);
        exception.Data[ErrorCodeKey] = SampleDataTruncatedCode;
        return exception;
    }

    /// <summary>Paints <paramref name="sampled"/> (the original or its prefiltered reduction by <paramref name="factorX"/> by <paramref name="factorY"/> blocks of the <paramref name="imageWidth"/> by <paramref name="imageHeight"/> original) through <paramref name="ctm"/> with bilinear sampling (the rotated/skewed fallback).</summary>
    private void CompositeSampledImage(Surface sampled, int imageWidth, int imageHeight, int factorX, int factorY, Matrix3x2 ctm, Matrix3x2 inverse)
    {
        var clip = _gs?.Clip;
        var corner00 = Vector2.Transform(new Vector2(0, 0), ctm);
        var corner10 = Vector2.Transform(new Vector2(1, 0), ctm);
        var corner01 = Vector2.Transform(new Vector2(0, 1), ctm);
        var corner11 = Vector2.Transform(new Vector2(1, 1), ctm);

        var minX = Math.Min(Math.Min(corner00.X, corner10.X), Math.Min(corner01.X, corner11.X));
        var maxX = Math.Max(Math.Max(corner00.X, corner10.X), Math.Max(corner01.X, corner11.X));
        var minY = Math.Min(Math.Min(corner00.Y, corner10.Y), Math.Min(corner01.Y, corner11.Y));
        var maxY = Math.Max(Math.Max(corner00.Y, corner10.Y), Math.Max(corner01.Y, corner11.Y));

        var startX = Math.Max(0, (int)Math.Floor(minX));
        var endX = Math.Min(_surface.Width - 1, (int)Math.Ceiling(maxX));
        var startY = Math.Max(0, (int)Math.Floor(minY));
        var endY = Math.Min(_surface.Height - 1, (int)Math.Ceiling(maxY));

        for (var y = startY; y <= endY; y++)
        {
            for (var x = startX; x <= endX; x++)
            {
                var devicePoint = new Vector2(x + 0.5f, y + 0.5f);
                var unitPoint = Vector2.Transform(devicePoint, inverse);
                var u = unitPoint.X;
                var v = unitPoint.Y;
                if (u < 0 || u >= 1 || v < 0 || v >= 1)
                {
                    continue;
                }

                var clipCoverage = clip?.GetCoverage(x, y) ?? 1f;
                if (clipCoverage <= 0f)
                {
                    continue;
                }

                var sourcePixel = SurfaceResampler.SampleBilinearReduced(sampled, u * imageWidth, (1 - v) * imageHeight, factorX, factorY, imageWidth, imageHeight);

                // Rounds AwayFromZero (not the default ToEven), so a clipped image's edge alpha never
                // differs by one level from a clipped vector fill's at an exact n + 0.5 midpoint.
                sourcePixel = ScaleAlpha(sourcePixel, clipCoverage);

                _surface[x, y] = Rgba32.CompositeOver(_surface[x, y], sourcePixel);
            }
        }
    }

    /// <summary>Reads a required integer dictionary entry (resolving an indirect reference).</summary>
    /// <exception cref="InvalidDataException">
    ///     Thrown when the entry is absent or does not resolve to a number.
    /// </exception>
    private int RequireIntEntry(PdfObject dictionary, string key)
    {
        var entry = dictionary.Get(key) ?? throw new InvalidDataException($"Stream is missing required /{key}.");
        var resolved = Resolve(entry);
        if (resolved.Kind != PdfKind.Number)
        {
            throw new InvalidDataException($"/{key} must be a number.");
        }

        return (int)resolved.Number;
    }
}
