using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;
using Kit = DemaConsulting.PdfKit;
using KitObjects = DemaConsulting.PdfKit.Objects;

namespace DemaConsulting.CanvasNet.Pdf;

/// <summary>
///     Decodes one PDF image, as listed by PdfKit (<see cref="Kit.PdfImageExtractor"/>), into an image file a consumer can
///     read: a PNG, or the image's own JPEG bytes when those are already a faithful image file.
/// </summary>
/// <remarks>
///     <para>
///         <strong>One image, one call.</strong> PdfKit lists the images of a page (image XObjects and inline images) but
///         never decodes pixels. <see cref="Decode"/> takes one such <see cref="Kit.PdfPageImage"/> and the PdfKit document
///         it came from (which resolves the indirect objects the image refers to: palettes, ICC profiles, function
///         streams, soft masks) and returns the file, without rendering the page. It runs the same decoders the page
///         renderer paints images with: <c>FlateDecode</c> and <c>LZWDecode</c> with predictors, <c>RunLengthDecode</c>,
///         <c>ASCII85Decode</c> and <c>ASCIIHexDecode</c> (removed by PdfKit), <c>DCTDecode</c>, <c>JPXDecode</c> (always
///         delivered as PNG) and <c>CCITTFaxDecode</c> (Group 3, one- and two-dimensional, and Group 4, with
///         <c>/EndOfLine</c>, <c>/EncodedByteAlign</c>, <c>/EndOfBlock</c>, an absent <c>/Rows</c> and
///         <c>/DamagedRowsBeforeError</c>) and <c>JBIG2Decode</c> (generic, symbol dictionary, text and refinement segments, with <c>/JBIG2Globals</c>); samples of 1, 2, 4, 8 and 16 bits; and the color spaces
///         DeviceGray, DeviceRGB, DeviceCMYK, CalGray, CalRGB, Lab, ICCBased (through its <c>/Alternate</c> or its
///         <c>/N</c>; the profile itself is not applied), Indexed over any of them (the palette as a string or a stream),
///         and Separation and DeviceN through function types 0, 2, 3 and 4. A JBIG2 image that uses pattern dictionary or
///         halftone segments, a CCITT or JBIG2 image in a
///         multi-component color space, and JPEG data that is not baseline or progressive 8-bit Huffman
///         (12-bit, arithmetic-coded, lossless, hierarchical) are <see cref="PdfImageDecodeStatus.Unsupported"/>. CMYK and
///         YCCK JPEG data and JPEG data with RGB components decode like any other JPEG (never passed through). The color
///         transform is decided in this order: the Adobe <c>APP14</c> marker's transform byte (0 none, 1 YCbCr, 2 YCCK),
///         with <c>/DecodeParms /ColorTransform</c> ignored; otherwise <c>/ColorTransform</c> when present (0 none, 1
///         YCbCr or YCCK); otherwise three components are YCbCr unless identified <c>R</c>, <c>G</c>, <c>B</c> (RGB) and
///         four are CMYK. CMYK
///         samples are the stored ones (Adobe JPEGs store them inverted, which a <c>/Decode [1 0 1 0 1 0 1 0]</c> undoes)
///         and are converted through the image's color space (DeviceCMYK, ICCBased with <c>/N</c> 4, or a Separation or
///         DeviceN of four components), reporting <c>cmyk-to-rgb</c>.
///     </para>
///     <para>
///         <strong>Never throws for content.</strong> A filter, color space or bit depth that cannot be handled, corrupt
///         data, an exceeded limit, and a PdfKit error while resolving the image's objects are returned as a result with a
///         <see cref="PdfImageDecodeResult.Status"/>, a stable <see cref="PdfImageDecodeResult.ReasonCode"/> and a
///         <see cref="PdfImageDecodeResult.Reason"/>. This differs on purpose from <see cref="PdfDocument.Render(int, int, int, PdfRenderOptions?)"/>,
///         which throws. Exceptions are reserved for <see langword="null"/> arguments and cancellation.
///     </para>
///     <para>
///         <strong>Passthrough rule.</strong> The image's own <c>DCTDecode</c> bytes are returned unchanged as
///         <c>image/jpeg</c> (<see cref="PdfImageDecodeStatus.Passthrough"/>) only when they are faithful on their own, that
///         is when <see cref="PdfImageDecodeOptions.AllowJpegPassthrough"/> is set and: <c>DCTDecode</c> is the image's
///         only image filter; the image is not a stencil mask; there is no <c>/Decode</c> inversion; there is no
///         <c>/SMask</c>, <c>/Mask</c> or <c>/SMaskInData</c> (unless <see cref="PdfImageDecodeOptions.ApplyMasks"/> is
///         <see langword="false"/>); the color space is DeviceGray, DeviceRGB, or ICCBased with <c>/N</c> 1 or 3, with a
///         matching JPEG component count; the JPEG is baseline or progressive 8-bit Huffman data; the JPEG is not
///         Adobe-inverted CMYK or YCCK (it has one or three components), and, for a JPEG without an Adobe marker (whose
///         transform otherwise decides), <c>/DecodeParms /ColorTransform</c> does not differ from what a viewer of the file
///         alone assumes (YCbCr, or RGB for the identifiers <c>R</c>, <c>G</c>, <c>B</c>); the JPEG's frame size equals <c>/Width</c> and <c>/Height</c>; and the
///         JPEG is complete (a scan follows its header and it ends with an end-of-image marker, only zero padding being
///         tolerated after it).
///         Otherwise the image is decoded to a PNG. An ICCBased JPEG that is passed through loses its profile, which is
///         reported as the <c>icc-profile-dropped</c> conversion. A passed-through image is not subject to
///         <see cref="PdfImageDecodeOptions.MaxPixels"/>, because no pixels are decoded.
///     </para>
///     <para>
///         <strong>Masks.</strong> A stencil mask (<c>/ImageMask true</c>) is delivered black where it paints and fully
///         transparent elsewhere (its paint color exists only when it is drawn). A soft mask (<c>/SMask</c>, with
///         <c>/Matte</c> un-premultiplied), an explicit <c>/Mask</c> stencil stream, a <c>/Mask</c> color-key array (for
///         data decoded from samples or <c>DCTDecode</c>) and the opacity channel of JPEG 2000 data
///         (<c>/SMaskInData</c>) become the PNG's alpha channel. A mask whose size differs from the image is scaled to the
///         image's pixel grid; a mask that cannot be read is left out and reported as a conversion. <c>/Decode</c> arrays
///         apply to images and masks.
///     </para>
///     <para>
///         <strong>Conversions.</strong> <see cref="PdfImageDecodeResult.Conversions"/> lists what was changed, by stable
///         code: <c>cmyk-to-rgb</c>, <c>cie-to-srgb</c> (CalGray, CalRGB, Lab), <c>tint-transform-to-rgb</c> (Separation,
///         DeviceN), <c>icc-profile-not-applied</c> (the profile was approximated by its alternate or device space),
///         <c>icc-profile-dropped</c> (passthrough), <c>bit-depth-reduced</c> (16-bit samples reduced to 8 bits),
///         <c>stencil-drawn-black</c>, <c>mask-scaled</c>, <c>matte-removed</c>, <c>soft-mask-ignored</c>,
///         <c>mask-ignored</c>, <c>color-key-mask-ignored</c> (a color key on JPEG 2000 or CCITT data),
///         <c>ccitt-damaged-rows-repaired</c> (damaged CCITT rows, within <c>/DamagedRowsBeforeError</c>, were replaced
///         by the row above them) and
///         <c>jpeg-colorspace-ignored</c> (the JPEG's components do not match <c>/ColorSpace</c>).
///     </para>
///     <para>
///         <strong>Determinism.</strong> For a given version of this library and .NET runtime the same input gives
///         byte-identical output (fixed PNG settings, no timestamps). The compressed PNG bytes can differ across .NET
///         versions or platforms, because the PNG encoder uses the runtime's zlib; compare or deduplicate on the decoded
///         pixels (or the passthrough bytes), not on the PNG file bytes.
///     </para>
///     <para>
///         <strong>Thread safety.</strong> The class is stateless: concurrent calls on <em>different</em> PdfKit documents
///         are safe. Calls on the <em>same</em> document follow PdfKit's rule (one thread per document), because the
///         decoder reads objects through it. The document is never disposed or modified by this class.
///     </para>
///     <para>
///         <strong>Side effects.</strong> None beyond reading the document's objects (PdfKit may cache them) and
///         allocating the decoded pixels, which are released before the call returns.
///     </para>
/// </remarks>
public static class PdfImageDecoder
{
    private static readonly PdfImageDecodeOptions DefaultOptions = new();

    /// <summary>
    ///     The pixel limit used when <see cref="PdfImageDecodeOptions.MaxPixels"/> is not set: the pixels of the largest
    ///     surface the renderer can draw into (8192 by 8192).
    /// </summary>
    private const long DefaultMaxPixels = (long)Surface.MaxDimension * Surface.MaxDimension;

    /// <summary>
    ///     Decodes one image listed by PdfKit into an encoded image file.
    /// </summary>
    /// <param name="document">
    ///     The PdfKit document the image was listed from; it resolves the indirect objects the image refers to. It must
    ///     still be open. It is not modified and not disposed.
    /// </param>
    /// <param name="image">The image to decode: an image XObject or an inline image.</param>
    /// <param name="options">
    ///     The options, or <see langword="null"/> for the defaults (passthrough allowed, masks applied, the renderer's
    ///     pixel limit).
    /// </param>
    /// <param name="cancellationToken">A token that cancels the decode between its stages.</param>
    /// <returns>
    ///     The result; see <see cref="PdfImageDecodeResult"/>. Content problems are reported in the result and never
    ///     thrown.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> or <paramref name="image"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested through <paramref name="cancellationToken"/>.</exception>
    public static PdfImageDecodeResult Decode(
        Kit.PdfDocument document,
        Kit.PdfPageImage image,
        PdfImageDecodeOptions? options = null,
        CancellationToken cancellationToken = default) =>
        DecodeObserved(document, image, options, cancellationToken, checkpoint: null);

    /// <summary>
    ///     Decodes like <see cref="Decode"/>, calling <paramref name="checkpoint"/> at every point where the cancellation
    ///     token is observed, so a test can cancel (or fail) deterministically from inside the work, without timing.
    /// </summary>
    /// <param name="document">The PdfKit document.</param>
    /// <param name="image">The image to decode.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="cancellationToken">The token of the caller.</param>
    /// <param name="checkpoint">The action invoked just before each cancellation check, or <see langword="null"/>.</param>
    /// <returns>The result.</returns>
    internal static PdfImageDecodeResult DecodeObserved(
        Kit.PdfDocument document,
        Kit.PdfPageImage image,
        PdfImageDecodeOptions? options,
        CancellationToken cancellationToken,
        Action? checkpoint)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(image);
        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            return DecodeCore(document, image, options ?? DefaultOptions, cancellationToken, checkpoint);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Only the caller's own cancellation escapes; a cancellation raised by a component without the caller's
            // token having been canceled is not the caller's request and is reported as a result (MapFailure)
            throw;
        }
        catch (Exception ex)
        {
            // Every reader failure, PdfKit exception, spent limit and unexpected codec failure on hostile data is
            // content: it is reported, never thrown (see the class remarks)
            return MapFailure(ex);
        }
    }

    /// <summary>Decodes the image; every failure surfaces as an exception for <see cref="Decode"/> to map.</summary>
    private static PdfImageDecodeResult DecodeCore(
        Kit.PdfDocument document,
        Kit.PdfPageImage image,
        PdfImageDecodeOptions options,
        CancellationToken cancellationToken,
        Action? checkpoint)
    {
        // PdfKit failures (malformed filter data, an unknown filter, a spent limit) surface as PdfException and are
        // mapped to a result by Failure
        var data = image.Decode();
        checkpoint?.Invoke();
        cancellationToken.ThrowIfCancellationRequested();
        if (options.AllowJpegPassthrough && TryPassThrough(image, data, options) is { } passedThrough)
        {
            return passedThrough;
        }

        var maxPixels = options.MaxPixels ?? DefaultMaxPixels;
        var export = new PdfDocument.ImageExportContext(maxPixels, options.ApplyMasks, cancellationToken, checkpoint);
        if (!image.IsImageMask && IsIccBased(image.ColorSpace))
        {
            export.Add("icc-profile-not-applied", "The ICC profile was approximated by its alternate or device color space");
        }

        // The host is a throw-away wrapper of the caller's document: it never disposes it and keeps no state
        using var host = PdfDocument.CreateImageHost(document);
        var bridged = host.BridgeImage(image.Dictionary, data, image.Resources);

        // The pixels are held in a raster, not a surface: the image is written to a file and never composited, so it is
        // limited by the pixel limit alone and not by the size of the largest surface
        ImageRaster raster;
        try
        {
            raster = host.DecodeImageForExport(bridged, export);
        }
        catch (InvalidDataException ex) when (IsTruncation(ex) && IsFlateDataCorrupt(image, data))
        {
            // PdfKit decodes damaged Flate data as far as it goes and reports nothing, so the image only shows as short of
            // samples; the stream itself says what is wrong
            return PdfImageDecodeResult.Failed(
                PdfImageDecodeStatus.Invalid, "invalid-compressed-data", "The image's FlateDecode data is corrupt.");
        }

        using (raster)
        {
            export.ThrowIfCancelled();

            // The PNG is written one row at a time, so no second copy of the pixels is made
            using var buffer = new MemoryStream();
            PngCodec.SaveRows(buffer, raster.Width, raster.Height, IsOpaque(raster) ? PngColorType.Rgb : PngColorType.Rgba, raster.GetRowBytes);
            return PdfImageDecodeResult.Decoded(buffer.ToArray(), raster.Width, raster.Height, [.. export.Conversions]);
        }
    }

    /// <summary>Determines whether an exception reports sample data shorter than the image's size needs.</summary>
    private static bool IsTruncation(InvalidDataException exception) =>
        exception.Data[PdfDocument.ErrorCodeKey] is PdfDocument.SampleDataTruncatedCode;

    /// <summary>
    ///     Determines whether the image's <c>FlateDecode</c> data is damaged, for an image that came out short of samples:
    ///     the stream, inflated strictly, is not a valid zlib stream (not zlib data at all, a corrupt block, or a failed
    ///     checksum). A stream that is valid but simply ends early is not damaged, and an image whose first filter is not
    ///     <c>FlateDecode</c> is not checked. The check runs only for an image that already failed, and reads no more than
    ///     what PdfKit decoded plus a small margin.
    /// </summary>
    /// <param name="image">The image.</param>
    /// <param name="decoded">What PdfKit decoded of the image's data, which bounds how much is inflated here.</param>
    /// <returns><see langword="true"/> when the data is not a valid zlib stream.</returns>
    private static bool IsFlateDataCorrupt(Kit.PdfPageImage image, KitObjects.PdfStreamDecodeResult decoded)
    {
        if (image.Filters.Count == 0 || image.Filters[0].Value != "FlateDecode")
        {
            return false;
        }

        // Inflate to nowhere: only whether the stream is valid matters, and the output is not kept
        var limit = decoded.Data.Length + (decoded.Data.Length / 4) + 65536L;
        try
        {
            using var input = new MemoryStream(image.EncodedData.ToArray());
            using var zlib = new System.IO.Compression.ZLibStream(input, System.IO.Compression.CompressionMode.Decompress);
            var scratch = new byte[8192];
            long total = 0;
            while (total <= limit)
            {
                var read = zlib.Read(scratch, 0, scratch.Length);
                if (read == 0)
                {
                    break;
                }

                total += read;
            }

            return false;
        }
        catch (InvalidDataException)
        {
            return true;
        }
    }

    /// <summary>
    ///     Returns the image's own JPEG bytes as the result when they are a faithful image file on their own (see the
    ///     passthrough rule in the class remarks), otherwise <see langword="null"/>.
    /// </summary>
    private static PdfImageDecodeResult? TryPassThrough(
        Kit.PdfPageImage image, KitObjects.PdfStreamDecodeResult data, PdfImageDecodeOptions options)
    {
        if (image.IsImageMask
            || data.RemainingFilters.Count != 1
            || data.RemainingFilters[0].Value != "DCTDecode"
            || (options.ApplyMasks && (image.SoftMask is not null || image.Mask is not null || image.SMaskInData != 0))
            || (image.Dictionary.ContainsKey("Decode") && !IsIdentityDecode(image.DecodeArray)))
        {
            return null;
        }

        var components = PassthroughComponents(image.ColorSpace);
        if (components is null
            || !PdfJpegHeader.IsComplete(data.Data.Span)
            || PdfJpegHeader.Read(data.Data.Span) is not { IsCommonEncoding: true, HasValidAdobeTransform: true } header
            || header.Components != components
            || header.Width != image.Width
            || header.Height != image.Height)
        {
            return null;
        }

        // An Adobe marker decides the transform and /ColorTransform is ignored, so such a JPEG is faithful on its own. Without
        // a marker, an explicit /ColorTransform that differs from what a viewer of the file alone assumes (YCbCr, or RGB for
        // the identifiers R, G, B) would change the colors, so the JPEG is decoded instead (only three-component data has one)
        if (header.Components == 3
            && header.AdobeTransform is null
            && data.RemainingDecodeParms.Count == 1
            && data.RemainingDecodeParms[0] is KitObjects.PdfDictionary parms
            && parms.TryGetValue("ColorTransform", out var transform)
            && transform is KitObjects.PdfNumber number
            && (number.ToDouble() != 0 ? 1 : 0) != header.OwnColorTransform)
        {
            return null;
        }

        List<PdfImageConversion> conversions = [];
        if (IsIccBased(image.ColorSpace))
        {
            conversions.Add(new PdfImageConversion("icc-profile-dropped", "The ICC profile of the image is not carried in the JPEG file"));
        }

        return PdfImageDecodeResult.PassedThrough(data.Data.ToArray(), header.Width, header.Height, conversions);
    }

    /// <summary>
    ///     Gets the JPEG component count a passed-through image must have: <c>1</c> for DeviceGray and ICCBased with
    ///     <c>/N</c> 1, <c>3</c> for DeviceRGB and ICCBased with <c>/N</c> 3, otherwise <see langword="null"/>.
    /// </summary>
    private static int? PassthroughComponents(Kit.PdfColorSpace? info) => info switch
    {
        { Family: Kit.PdfColorSpaceFamily.DeviceGray } => 1,
        { Family: Kit.PdfColorSpaceFamily.DeviceRgb } => 3,
        Kit.PdfIccBasedColorSpace { N: 1 or 3 } icc => icc.N,
        _ => null,
    };

    /// <summary>Determines whether a color space is ICCBased, or Indexed over an ICCBased base.</summary>
    private static bool IsIccBased(Kit.PdfColorSpace? info) => info switch
    {
        Kit.PdfIccBasedColorSpace => true,
        Kit.PdfIndexedColorSpace indexed => IsIccBased(indexed.Base),
        _ => false,
    };

    /// <summary>Determines whether a <c>/Decode</c> array maps every component to its natural range (<c>[0 1]</c> pairs).</summary>
    private static bool IsIdentityDecode(IReadOnlyList<double>? decode)
    {
        if (decode is null || decode.Count == 0 || decode.Count % 2 != 0)
        {
            return false;
        }

        for (var i = 0; i < decode.Count; i += 2)
        {
            if (Math.Abs(decode[i]) > 1e-9 || Math.Abs(decode[i + 1] - 1.0) > 1e-9)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Determines whether every pixel of the raster is fully opaque, so the PNG needs no alpha channel.</summary>
    private static bool IsOpaque(ImageRaster raster)
    {
        for (var y = 0; y < raster.Height; y++)
        {
            foreach (var pixel in raster.GetRowSpan(y))
            {
                if (pixel.A != 255)
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>
    ///     Maps an exception raised while decoding to the failed result that reports it. Internal so the mapping of
    ///     failures that are hard to provoke from a document (a spent PdfKit limit, an out-of-memory condition) can be
    ///     tested directly.
    /// </summary>
    /// <param name="exception">The exception.</param>
    /// <returns>The failed result.</returns>
    internal static PdfImageDecodeResult MapFailure(Exception exception)
    {
        var reason = PdfDocument.OneLine(exception.Message);
        switch (exception)
        {
            case Kit.PdfException { Code: Kit.PdfErrorCodes.FilterUnsupported }:
                return PdfImageDecodeResult.Failed(PdfImageDecodeStatus.Unsupported, "unsupported-filter", reason);
            case Kit.PdfException kit:
                return MapFailure(PdfDocument.MapKitImageException(kit));
            case PdfDocument.PdfImageTooLargeException:
                return PdfImageDecodeResult.Failed(PdfImageDecodeStatus.TooLarge, "image-too-large", reason);
            case PdfRenderLimitException:
                return PdfImageDecodeResult.Failed(PdfImageDecodeStatus.TooLarge, "limit-exceeded", reason);
            case OutOfMemoryException:
                return PdfImageDecodeResult.Failed(PdfImageDecodeStatus.TooLarge, "out-of-memory", "There is not enough memory to decode the image.");
            case OperationCanceledException:
                // Not the caller's cancellation (that one is rethrown by DecodeObserved): a component gave up by itself
                return PdfImageDecodeResult.Failed(
                    PdfImageDecodeStatus.Invalid, "invalid-image-data", "The decoding was canceled by a component, not by the caller.");
            case ObjectDisposedException:
                return PdfImageDecodeResult.Failed(PdfImageDecodeStatus.Invalid, "document-disposed", "The PDF document has been disposed.");
            case UnsupportedImageFeatureException unsupported:
                return FailUnsupported(unsupported, reason);
            case InvalidDataException when exception.InnerException is Kit.PdfException inner:
                return PdfImageDecodeResult.Failed(
                    PdfImageDecodeStatus.Invalid, "invalid-pdf-data", $"{PdfImageDecodeResult.EndWithPeriod(reason)} PdfKit error: {inner.Code}.");
            case InvalidDataException:
                return PdfImageDecodeResult.Failed(PdfImageDecodeStatus.Invalid, "invalid-image-data", reason);
            default:
                // A codec failing on hostile data in a way its own contract does not name is still bad data, not a bug to throw
                return PdfImageDecodeResult.Failed(
                    PdfImageDecodeStatus.Invalid, "invalid-image-data", $"The image data could not be decoded ({exception.GetType().Name}): {reason}");
        }
    }

    /// <summary>Maps an unsupported feature, by the stable feature code of the pipeline, to its result.</summary>
    private static PdfImageDecodeResult FailUnsupported(UnsupportedImageFeatureException exception, string reason)
    {
        const string filterPrefix = "pdf-filter-";
        var feature = exception.Feature;
        if (feature.StartsWith(filterPrefix, StringComparison.Ordinal))
        {
            return PdfImageDecodeResult.Failed(
                PdfImageDecodeStatus.Unsupported, "unsupported-filter", $"{feature[filterPrefix.Length..]} is not supported.");
        }

        if (feature == "pdf-image-tint-budget")
        {
            return PdfImageDecodeResult.Failed(PdfImageDecodeStatus.TooLarge, "limit-exceeded", reason);
        }

        var code = feature switch
        {
            _ when feature.StartsWith("pdf-colorspace-", StringComparison.Ordinal) || feature is "pdf-ccittfax-colorspace" or "pdf-jbig2-colorspace" => "unsupported-color-space",
            _ when feature.StartsWith("pdf-image-bitdepth", StringComparison.Ordinal) => "unsupported-bit-depth",
            _ when feature.StartsWith("pdf-jpeg", StringComparison.Ordinal) => "unsupported-jpeg",
            _ when feature.StartsWith("pdf-jpx", StringComparison.Ordinal) => "unsupported-jpx",
            _ when feature.StartsWith("jbig2-", StringComparison.Ordinal) => "unsupported-jbig2",
            _ => "unsupported-feature",
        };
        return PdfImageDecodeResult.Failed(PdfImageDecodeStatus.Unsupported, code, reason);
    }
}
